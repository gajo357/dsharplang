using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorOwnedEarlyReturnTests
{
    private const string Common = """
        module Demo
        type Request { stop: bool
            divisor: int
            cleanup: int
            reason: string }
        type Output { value: int }
        async fn later(value: int): int { value }
        fn stopNow(value: bool): bool { value }
        fn rejected(): Result<int, string> { Error("arbitrary") }
        fn targetAnswer(): Result<int, string> { Success(42) }
        fn isStopped(result: Result<int, string>): bool {
            match result { Success(_) => false
                Error(reason) => reason == "stopped" }
        }
        fn isAnswer(result: Result<int, string>): bool {
            match result { Success(value) => value == 42
                Error(_) => false }
        }
        resource Reader(cleanup: int) {
            async read(input: int): int { 36 / await later(input) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        actor Worker { Handle(message: Output): Result<int, string> { Success(message.value) } }
        """;

    private const string Guard = "if message.stop { return Error(message.reason) }";
    private const string OtherBranch = "if !message.stop { () } else { return Error(message.reason) }";

    private static string Actor(string name, string guard, string tail = "await reader.read(message.divisor)") => $$"""

        actor {{name}} { Handle(message: Request): Result<int, string> {
            let output =
                using reader = Reader(message.cleanup) {
                    {{guard}}
                    {{tail}}
                }
            await Invoke<Worker>(Output { value = output })
        } }
        """;

    [Fact]
    public async Task EarlyReturnReleasesOwnedScopeAndSkipsInvoke()
    {
        const string path = "owned-early-return.ds";
        var compiled = DSharpCompiler.Compile(Common + Actor("First", Guard) + Actor("Second", OtherBranch), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));

        (string Code, string Guard, string Tail)[] invalid =
        [
            ("DS2047", "if stopNow(message.stop) { return Error(message.reason) }", "await reader.read(message.divisor)"),
            ("DS2047", "if message.stop { return rejected() }", "await reader.read(message.divisor)"),
            ("DS2041", "if message.stop { return reader }", "await reader.read(message.divisor)"),
            ("DS2047", "if message.stop { return await Invoke<Worker>(Output { value = message.divisor }) }", "await reader.read(message.divisor)"),
            ("DS2047", Guard, "message.divisor")
        ];
        foreach (var (code, guard, tail) in invalid)
        {
            var rejected = DSharpCompiler.Compile(Common + Actor("Rejected", guard, tail), path);
            Assert.Null(rejected.CSharp);
            Assert.True(rejected.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code} for {guard}: {string.Join("; ", rejected.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-owned-early-return-");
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
            Assert.Contains("owned early return passed", output);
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
            throw new TimeoutException("Generated early return host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated early return host failed: {output}");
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

            static async Task<object> Start(int index, Dispatcher dispatcher, bool stop, int divisor, int cleanup)
            {
                var type = Types.Single(type => type.Name == "__DSharp_Actor_" + index);
                var handle = type.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var actor = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null, [dispatcher], null)!;
                var message = Activator.CreateInstance(handle.GetParameters()[0].ParameterType, stop, divisor, cleanup, "stopped")!;
                var task = (Task)handle.Invoke(actor, [message])!;
                await task.WaitAsync(TimeSpan.FromSeconds(10));
                return task.GetType().GetProperty("Result")!.GetValue(task)!;
            }

            static async Task Main()
            {
                foreach (var index in new[] { 1, 2 })
                {
                    var continued = new Dispatcher();
                    Require((bool)Call("isAnswer", await Start(index, continued, false, 6, 0)) && continued.Calls == 1,
                        "the continuing path must perform its owned operation before one Invoke");
                    var stopped = new Dispatcher();
                    Require((bool)Call("isStopped", await Start(index, stopped, true, 0, 0)) && stopped.Calls == 0,
                        "early return must skip the operation that would divide by zero, and Invoke");

                    await Fault<OverflowException>(index, true, 0, 1);
                    await Fault<DivideByZeroException>(index, false, 0, 0);
                    await Fault<OverflowException>(index, false, 0, 1);
                    await Fault<OverflowException>(index, false, 6, 1);
                }
                Console.WriteLine("owned early return passed");
            }

            static async Task Fault<T>(int index, bool stop, int divisor, int cleanup) where T : Exception
            {
                var dispatcher = new Dispatcher();
                try { await Start(index, dispatcher, stop, divisor, cleanup); throw new Exception("expected an operation or release fault"); }
                catch (T) { }
                Require(dispatcher.Calls == 0, "a fault must prevent Invoke");
            }

            sealed class Dispatcher : IActorDispatcher
            {
                public int Calls;
                public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
                {
                    Calls++;
                    Require(route.Key == "Demo.Worker" && (int)message!.GetType().GetProperty("value")!.GetValue(message)! == 6,
                        "the Invoke message must use the owned operation's result");
                    return Task.FromResult((TResult)Call("targetAnswer"));
                }

                public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
                public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
            }
        }
        """;
}
