using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorOwnedOperationResultTests
{
    private const string Common = """
        module Demo
        type Request { first: int
            denominator: int
            cleanup: int }
        type Output { value: int }
        async fn later(value: int): int { value }
        fn validate(input: int): Result<int, string> {
            if input > 0 { Success(input * 3) } else { Error("rejected") }
        }
        resource Reader(cleanup: int) {
            syncCheck(input: int): Result<int, string> { validate(input) }
            async check(input: int): Result<int, string> { validate(await later(input)) }
            otherError(): Result<int, bool> { Error(false) }
            async consume(numerator: int, denominator: int): int {
                let divisor = await later(denominator)
                numerator / divisor
            }
            async release(): Unit {
                let value = await later(cleanup)
                let checked = 2147483647 + value
                ()
            }
        }
        fn targetAnswer(): Result<int, string> { Success(42) }
        fn isAnswer(result: Result<int, string>): bool {
            match result { Success(value) => value == 42
                Error(_) => false }
        }
        fn isRejected(result: Result<int, string>): bool {
            match result { Success(_) => false
                Error(value) => value == "rejected" }
        }
        actor Worker { Handle(message: Output): Result<int, string> { Success(message.value) } }
        """;

    private static string Actor(string name, string operation) => $$"""

        actor {{name}} { Handle(message: Request): Result<int, string> {
            let output =
                using reader = Reader(message.cleanup) {
                    let value = {{operation}}
                    await reader.consume(value, message.denominator)
                }
            await Invoke<Worker>(Output { value = output })
        } }
        """;

    [Fact]
    public async Task OwnedOperationResultReleasesBeforeReturningErrorOrInvoking()
    {
        const string path = "owned-operation-result.ds";
        var compiled = DSharpCompiler.Compile(Common +
            Actor("AsyncCaller", "(await reader.check(message.first))?") +
            Actor("SyncCaller", "reader.syncCheck(message.first)?"), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));

        foreach (var (operation, code) in new (string, string)[]
        {
            ("validate(message.first)?", "DS2047"),
            ("reader.check(message.first)?", "DS2041"),
            ("reader.otherError()?", "DS2025"),
            ("(await Invoke<Worker>(Output { value = message.first }))?", "DS2047"),
            ("(await reader.check(message.first + 1))?", "DS2047")
        })
        {
            var rejected = DSharpCompiler.Compile(Common + Actor("Rejected", operation), path);
            Assert.Null(rejected.CSharp);
            Assert.Contains(rejected.Diagnostics, diagnostic => diagnostic.Code == code && diagnostic.Path == path);
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-owned-operation-result-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"), Host);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.csproj"), $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType>
                    <AssemblyName>DSR</AssemblyName>
                    <TargetFramework>net11.0</TargetFramework>
                    <ImplicitUsings>enable</ImplicitUsings>
                    <Nullable>enable</Nullable>
                    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
                  </PropertyGroup>
                  <ItemGroup><Reference Include="DSharp.Runtime"><HintPath>{SecurityElement.Escape(runtime)}</HintPath></Reference></ItemGroup>
                </Project>
                """);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "global.json"),
                """{"sdk":{"version":"11.0.100","rollForward":"disable"}}""");
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "NuGet.Config"),
                "<configuration><packageSources><clear/></packageSources></configuration>");
            await Run(directory.FullName, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            var output = await Run(directory.FullName, Path.Combine(directory.FullName, "bin/Release/net11.0/DSR.dll"));
            Assert.Contains("owned operation results passed", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    private static async Task<string> Run(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException("Generated owned operation host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated owned operation host failed: {output}");
        return output;
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            static readonly Type[] Types = typeof(Program).Assembly.GetTypes();
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
            static object Call(string name, params object[] arguments) => Types.SelectMany(type =>
                type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
                .Single(method => method.Name == name).Invoke(null, arguments)!;

            static async Task<object> Start(int index, Dispatcher dispatcher, int first, int denominator, int cleanup)
            {
                var type = Types.Single(type => type.Name == "__DSharp_Actor_" + index);
                var handle = type.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var actor = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null, [dispatcher], null)!;
                var message = Activator.CreateInstance(handle.GetParameters()[0].ParameterType, first, denominator, cleanup)!;
                var task = (Task)handle.Invoke(actor, [message])!;
                await task.WaitAsync(TimeSpan.FromSeconds(10));
                return task.GetType().GetProperty("Result")!.GetValue(task)!;
            }

            static async Task Main()
            {
                foreach (var index in new[] { 1, 2 })
                {
                    var success = new Dispatcher();
                    Require((bool)Call("isAnswer", await Start(index, success, 6, 2, 0)) && success.Calls == 1,
                        "the owned result must supply the later operation before one Invoke");

                    var rejected = new Dispatcher();
                    Require((bool)Call("isRejected", await Start(index, rejected, -1, 0, 0)) && rejected.Calls == 0,
                        "a typed rejection must skip a failing later operation and Invoke");

                    await Fault<OverflowException>(index, -1, 0, 1);
                    await Fault<DivideByZeroException>(index, 6, 0, 0);
                    await Fault<OverflowException>(index, 6, 0, 1);
                    await Fault<OverflowException>(index, 6, 2, 1);
                }
                Console.WriteLine("owned operation results passed");
            }

            static async Task Fault<T>(int index, int first, int denominator, int cleanup) where T : Exception
            {
                var dispatcher = new Dispatcher();
                try { await Start(index, dispatcher, first, denominator, cleanup); throw new Exception("expected an operation or release fault"); }
                catch (T) { }
                Require(dispatcher.Calls == 0, "a fault must prevent Invoke");
            }

            sealed class Dispatcher : IActorDispatcher
            {
                public int Calls;
                public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
                {
                    Calls++;
                    Require(route.Key == "Demo.Worker" && (int)message!.GetType().GetProperty("value")!.GetValue(message)! == 9,
                        "the Invoke message must use the checked result from the scope");
                    return Task.FromResult((TResult)Call("targetAnswer"));
                }

                public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
                public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
            }
        }
        """;
}
