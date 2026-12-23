using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorInlineProviderBeforeInvokeTests
{
    private const string Common = """
        module Demo
        type Request { value: int }
        fn identity(value: int): int { value }
        resource Reader(value: int) {
            read(): int { value }
            release(): Unit { let checked = 1 / (value * (value + 1))
                () }
        }
        interface Source {
            open(value: int): Reader
            openDefault(value: int): Reader { open(value) }
            async openAsync(value: int): Reader
            async openAgain(value: int): Reader { await openAsync(value) }
            tryOpen(value: int): Result<Reader, string>
            tryDefault(value: int): Result<Reader, string> { tryOpen(value) }
            async tryAsync(value: int): Result<Reader, string>
            async tryAgain(value: int): Result<Reader, string> { await tryAsync(value) }
            wrong(value: int): Result<Reader, bool>
        }
        type Provider: Source {
            seed: int
            fn open(value) { Reader(value) }
            fn openAsync(value) { Reader(value) }
            fn tryOpen(value) { if value >= 0 { Success(Reader(value)) } else { Error("missing") } }
            fn tryAsync(value) { if value >= 0 { Success(Reader(value)) } else { Error("missing") } }
            fn wrong(value) { Success(Reader(value)) }
        }
        fn targetSuccess(): Result<int, string> { Success(42) }
        fn isSuccess(value: Result<int, string>): bool {
            match value { Success(number) => number == 42
                Error(_) => false }
        }
        fn isMissing(value: Result<int, string>): bool {
            match value { Success(_) => false
                Error(error) => error == "missing" }
        }
        actor Worker { Handle(message: Request): int { message.value } }
        actor ResultWorker { Handle(message: Request): Result<int, string> { Success(message.value) } }
        """;

    [Fact]
    public async Task InlineProviderDefaultsTransferBeforeActorInvoke()
    {
        string[] invalid =
        [
            "let value = using item = Provider { seed = identity(7) }.openDefault(7) { item.read() }\n await Invoke<Worker>(Request { value = value })",
            "let value = using item = Provider { seed = 7 }.openDefault(identity(7)) { item.read() }\n await Invoke<Worker>(Request { value = value })",
            "let provider = Provider { seed = 7 }\n let value = using item = provider.openDefault(7) { item.read() }\n await Invoke<Worker>(Request { value = value })",
            "let value = using item = Provider { seed = 7 }.openAgain(7) { item.read() }\n await Invoke<Worker>(Request { value = value })",
            "let item = Provider { seed = 7 }.openDefault(7)\n await Invoke<Worker>(message)",
            "using item = Provider { seed = 7 }.openDefault(7) { await Invoke<Worker>(message) }"
        ];
        string[] expected = ["DS2047", "DS2047", "DS2047", "DS2041", "DS2041", "DS2047"];
        foreach (var (body, code) in invalid.Zip(expected))
        {
            var result = DSharpCompiler.Compile(Common + "\nactor Caller { Handle(message: Request): int { " + body + " } }", "invalid-inline-provider.ds");
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(d => d.Code == code),
                $"Expected {code} for {body}: {string.Join("; ", result.Diagnostics)}");
            Assert.All(result.Diagnostics, d => Assert.Equal("invalid-inline-provider.ds", d.Path));
        }
        var wrong = DSharpCompiler.Compile(Common + "\nactor Caller { Handle(message: Request): Result<int, string> { let value = using item = Provider { seed = 7 }.wrong(7)? { item.read() }\n await Invoke<ResultWorker>(Request { value = value }) } }", "wrong-provider-error.ds");
        Assert.Null(wrong.CSharp);
        Assert.Contains(wrong.Diagnostics, d => d.Code == "DS2025");
        const string actors = """
            actor Caller { Handle(message: Request): int {
                let value = using item = Provider { seed = message.value }.openDefault(message.value) { item.read() }
                await Invoke<Worker>(Request { value = value })
            } }
            actor AsyncCaller { Handle(message: Request): int {
                let value = using item = await Provider { seed = message.value }.openAgain(message.value) { item.read() }
                await Invoke<Worker>(Request { value = value })
            } }
            actor ResultCaller { Handle(message: Request): Result<int, string> {
                let value = using item = Provider { seed = message.value }.tryDefault(message.value)? { item.read() }
                await Invoke<ResultWorker>(Request { value = value })
            } }
            actor AsyncResultCaller { Handle(message: Request): Result<int, string> {
                let value = using item = (await Provider { seed = message.value }.tryAgain(message.value))? { item.read() }
                await Invoke<ResultWorker>(Request { value = value })
            } }
            """;
        var compiled = DSharpCompiler.Compile(Common + "\n" + actors, "actor-inline-provider.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected completed provider factory scopes: {string.Join("; ", compiled.Diagnostics)}");
        var root = RepositoryRoot();
        var runtime = Path.Combine(root, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime missing: {runtime}");
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-inline-provider-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), Host);
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup><ItemGroup><Reference Include=\"DSharp.Runtime\"><HintPath>{SecurityElement.Escape(runtime)}</HintPath></Reference></ItemGroup></Project>");
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var build = await Run(directory, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            Assert.True(build.ExitCode == 0, $"Generated host build failed: {build.Output}");
            var execution = await Run(directory, Path.Combine(directory, "bin/Release/net11.0/Generated.dll"));
            Assert.True(execution.ExitCode == 0 && execution.Output.Contains("inline provider passed"), $"Generated host failed: {execution.Output}");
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
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Generated host timed out."); }
        return (process.ExitCode, await stdout + await stderr);
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;
        static class Program
        {
            static readonly MethodInfo[] Methods = typeof(Program).Assembly.GetTypes()
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly)).ToArray();
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
            public static object Call(string name, params object?[] args) => Methods.Single(m => m.Name == name).Invoke(null, args)!;
            static Task Start(int index, Fake dispatcher, int value)
            {
                var type = typeof(Program).Assembly.GetTypes().Single(t => t.Name == "__DSharp_Actor_" + index);
                var handle = type.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var instance = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null, [dispatcher], null)!;
                var message = Activator.CreateInstance(handle.GetParameters().Single().ParameterType, value)!;
                return (Task)handle.Invoke(instance, [message])!;
            }
            static async Task<object> Outcome(Task task)
            {
                await task.WaitAsync(TimeSpan.FromSeconds(10));
                return task.GetType().GetProperty("Result")!.GetValue(task)!;
            }
            static async Task Main()
            {
                foreach (var index in new[] { 2, 3, 4, 5 })
                {
                    var ok = new Fake();
                    var result = await Outcome(Start(index, ok, 7));
                    Require(ok.Calls == 1 && (index < 4 ? (int)result == 42 : (bool)Call("isSuccess", result)), "factory success result");
                    var broken = new Fake();
                    try { await Outcome(Start(index, broken, 0)); throw new Exception("expected cleanup fault"); }
                    catch (DivideByZeroException) { }
                    Require(broken.Calls == 0, "cleanup fault must prevent admission");
                    if (index >= 4)
                    {
                        var missing = new Fake();
                        result = await Outcome(Start(index, missing, -1));
                        Require(missing.Calls == 0 && (bool)Call("isMissing", result), "provider error must propagate without dispatch");
                    }
                }
                Console.WriteLine("inline provider passed");
            }
        }
        sealed class Fake : IActorDispatcher
        {
            public int Calls;
            public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                Calls++;
                if ((route.Key != "Demo.Worker" && route.Key != "Demo.ResultWorker") ||
                    (int)message!.GetType().GetProperty("value")!.GetValue(message)! != 7) throw new Exception("wrong route or data");
                var result = typeof(TResult) == typeof(int) ? (object)42 : Program.Call("targetSuccess");
                return Task.FromResult((TResult)result);
            }
            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
