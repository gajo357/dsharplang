using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorHelperResultTests
{
    [Fact]
    public async Task UnitAndBusinessErrorSurviveScopedHelperInvoke()
    {
        const string source = """
            module Demo
            type Request { value: int }
            actor EmptyTarget { Handle(message: Request): Unit { () } }
            actor ErrorTarget { Handle(message: Request): Result<int, string> { Error("actor-body") } }
            actor UnitCaller {
                async helper(message: Request): Unit { await Invoke<EmptyTarget>(message) }
                Handle(message: Request): Unit { await helper(message) }
            }
            actor ErrorCaller {
                async helper(message: Request): Result<int, string> { await Invoke<ErrorTarget>(message) }
                Handle(message: Request): Result<int, string> { await helper(message) }
            }
            fn businessError(): Result<int, string> { Error("declined") }
            fn isBusinessError(value: Result<int, string>): bool {
                match value { Success(_) => false
                    Error(error) => error == "declined" }
            }
            """;
        var compiled = DSharpCompiler.Compile(source, "actor-helper-results.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected typed helper results: {string.Join("; ", compiled.Diagnostics)}");
        var unit = Assert.Single(compiled.Actors, actor => actor.Name == "UnitCaller");
        var error = Assert.Single(compiled.Actors, actor => actor.Name == "ErrorCaller");
        Assert.True(unit.RequiresDispatcher && error.RequiresDispatcher);
        var root = RepositoryRoot();
        var runtime = Path.Combine(root, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime ABI missing: {runtime}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-helper-results-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), compiled.CSharp!);
            var host = HostProgram.Replace("UNIT_CALLER", unit.ImplementationName, StringComparison.Ordinal)
                .Replace("ERROR_CALLER", error.ImplementationName, StringComparison.Ordinal);
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), host);
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup><ItemGroup><Reference Include=\"DSharp.Runtime\"><HintPath>{SecurityElement.Escape(runtime)}</HintPath></Reference></ItemGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var build = await Run(directory, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            Assert.True(build.ExitCode == 0, $"Helper result host build failed: {build.Output}");
            var hostResult = await Run(directory, Path.Combine(directory, "bin/Release/net11.0/Generated.dll"));
            Assert.True(hostResult.ExitCode == 0 && hostResult.Output.Contains("helper results passed"), $"Helper result host failed: {hostResult.Output}");
        }
        finally { Directory.Delete(directory, true); }
    }

    private static string RepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "DSharp.slnx"))) current = current.Parent;
        return current?.FullName ?? throw new InvalidOperationException("Repository root was not found.");
    }

    private static async Task<(int ExitCode, string Output)> Run(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment.Remove("DSHARP_RUNTIME_ASSEMBLY");
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Actor helper result test timed out."); }
        return (process.ExitCode, await stdout + await stderr);
    }

    private const string HostProgram = """
        using System.Reflection;
        using DSharp.Runtime;
        static class Program
        {
            private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
            private static async Task<object?> Result(Task task)
            {
                await task.WaitAsync(TimeSpan.FromSeconds(10));
                return task.GetType().GetProperty("Result")!.GetValue(task);
            }
            private static async Task Main()
            {
                var methods = typeof(Program).Assembly.GetTypes().SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly)).ToArray();
                var unit = methods.Single(method => method.Name == "UNIT_CALLER");
                var error = methods.Single(method => method.Name == "ERROR_CALLER");
                Require(!unit.IsPublic && !error.IsPublic, "actor bodies remain internal");
                var parameters = unit.GetParameters();
                Require(parameters.Length == 2 && parameters[0].ParameterType == typeof(IActorDispatcher), "scoped dispatcher is required");
                Require(error.GetParameters()[1].ParameterType == parameters[1].ParameterType, "input contracts match");
                var messageA = Activator.CreateInstance(parameters[1].ParameterType, 7)!;
                var messageB = Activator.CreateInstance(parameters[1].ParameterType, 8)!;
                var hostA = new Fake();
                var hostB = new Fake();
                var pendingUnit = (Task)unit.Invoke(null, new[] { (object)hostA, messageA })!;
                var pendingError = (Task)error.Invoke(null, new[] { (object)hostB, messageB })!;
                Require(hostA.Calls.Count == 1 && hostB.Calls.Count == 1, "each helper invokes exactly once");
                var callA = hostA.Calls[0];
                var callB = hostB.Calls[0];
                Require((string)callA.Route.GetType().GetProperty("Key")!.GetValue(callA.Route)! == "Demo.EmptyTarget", "Unit route");
                Require((string)callB.Route.GetType().GetProperty("Key")!.GetValue(callB.Route)! == "Demo.ErrorTarget", "business error route");
                Require(ReferenceEquals(messageA, callA.Message) && ReferenceEquals(messageB, callB.Message), "exact input forwarded");
                Require(callA.ResultType == unit.ReturnType.GetGenericArguments()[0] && callB.ResultType == error.ReturnType.GetGenericArguments()[0], "typed target results");
                Require(!pendingUnit.IsCompleted && !pendingError.IsCompleted, "hosts remain independently pending");
                var business = methods.Single(method => method.Name == "businessError").Invoke(null, null)!;
                callB.Complete(business);
                var response = await Result(pendingError);
                Require((bool)methods.Single(method => method.Name == "isBusinessError").Invoke(null, new[] { response })!, "business error is preserved");
                Require(!pendingUnit.IsCompleted, "one host cannot complete the other");
                callA.Complete(Activator.CreateInstance(callA.ResultType));
                Require(await Result(pendingUnit) is not null, "Unit result survives one await");
                Console.WriteLine("helper results passed");
            }
        }
        sealed class Fake : IActorDispatcher
        {
            public readonly List<Call> Calls = new();
            public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                var completion = new TaskCompletionSource<TResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                Calls.Add(new Call(route, message, typeof(TResult), value => completion.SetResult((TResult)value!)));
                return completion.Task;
            }
            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        sealed record Call(object Route, object? Message, Type ResultType, Action<object?> Complete);
        """;
}
