using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class OwnedScopePerItemTests
{
    private const string ProgramSource = """
        module Demo
        type Item { divisor: int
            input: int
            cleanup: int }
        type Request { entries: List<Item>
            value: int }
        async fn later(value: int): int { value }
        fn entries(input: List<Item>): List<Item> { input }
        fn identity(value: int): int { value }
        fn emptyRequest(): Request { Request { entries = []
            value = 7 } }
        fn pairRequest(firstOpen: int, firstInput: int, firstCleanup: int,
            secondOpen: int, secondInput: int, secondCleanup: int): Request {
            let first = Item { divisor = firstOpen
                input = firstInput
                cleanup = firstCleanup }
            let second = Item { divisor = secondOpen
                input = secondInput
                cleanup = secondCleanup }
            Request { entries = [first, second]
                value = 7 }
        }
        resource Writer(seed: int, cleanup: int) {
            async write(input: int): Unit {
                let value = await later(input)
                let nonzero = seed / value
                let checked = 1 + value
                ()
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn open(divisor: int, cleanup: int): Writer { Writer(84 / divisor, cleanup) }
        actor Worker { Handle(message: Request): int { message.value } }
        async fn relay(message: Request): int { await Invoke<Worker>(message) }
        """;

    private const string Loop = """
        for item in message.entries {
            using writer = open(item.divisor, item.cleanup) {
                await writer.write(item.input)
            }
        }
        """;

    private static string Direct(string prefix = Loop, string result = "await Invoke<Worker>(message)") => $$"""

        actor Direct { Handle(message: Request): int {
            {{prefix}}
            {{result}}
        } }
        """;

    private static string Relays(string prefix = Loop) => $$"""

        actor Ordinary { Handle(message: Request): int {
            {{prefix}}
            await relay(message)
        } }
        actor Helper {
            async send(message: Request): int { await Invoke<Worker>(message) }
            Handle(message: Request): int {
                {{prefix}}
                await send(message)
            }
        }
        """;

    [Fact]
    public async Task EachIterationReleasesItsOwnResourceBeforeTheNextAcquisitionOrActorWait()
    {
        const string path = "owned-scope-per-item.ds";
        const string operation = "await writer.write(item.input)";
        (string Caller, string Code)[] invalid =
        [
            (Direct(Loop.Replace("in message.entries", "in entries(message.entries)", StringComparison.Ordinal)), "DS2047"),
            (Direct(Loop.Replace("item.divisor,", "identity(item.divisor),", StringComparison.Ordinal)), "DS2047"),
            (Direct("for item in message.entries { () }"), "DS2047"),
            (Direct(Loop.Replace(operation, "()", StringComparison.Ordinal)), "DS2047"),
            (Direct(Loop.Replace(operation, "writer.write(item.input)", StringComparison.Ordinal)), "DS2041"),
            (Direct(Loop.Replace(operation, "let ignored = await Invoke<Worker>(message)\n ()", StringComparison.Ordinal)), "DS2047"),
            (Direct(result: "await Invoke<Worker>(Request { entries = []\n value = item.input })"), "DS2007"),
            (Relays("for item in message.entries { () }"), "DS2047")
        ];
        foreach (var (caller, code) in invalid)
        {
            var rejected = DSharpCompiler.Compile(ProgramSource + caller, path);
            Assert.Null(rejected.CSharp);
            Assert.True(rejected.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code} in per-item resource scope: {string.Join("; ", rejected.Diagnostics)}");
        }

        var compiled = DSharpCompiler.Compile(ProgramSource + Direct() + Relays(), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        var callers = new[] { "Direct", "Ordinary", "Helper" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-owned-scope-per-item-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            var methodNames = string.Join(", ", callers.Select(actor => $"\"{actor.ImplementationName}\""));
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                Host.Replace("CALLER_METHODS", methodNames, StringComparison.Ordinal));
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.csproj"), $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType>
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
            var output = await Run(directory.FullName, Path.Combine(directory.FullName, "bin/Release/net11.0/Generated.dll"));
            Assert.Contains("per-item owned scopes passed", output);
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
            throw new TimeoutException("Generated per-item owned scope host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated per-item owned scope host failed: {output}");
        return output;
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
            static readonly MethodInfo[] Methods = typeof(Program).Assembly.GetTypes()
                .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.Public |
                    BindingFlags.NonPublic | BindingFlags.DeclaredOnly)).ToArray();

            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static MethodInfo Find(string name) => Methods.Single(method => method.Name == name);
            static object Pair(int firstOpen, int firstInput, int firstCleanup, int secondOpen, int secondInput, int secondCleanup) =>
                Find("pairRequest").Invoke(null, [firstOpen, firstInput, firstCleanup, secondOpen, secondInput, secondCleanup])!;

            static async Task Main()
            {
                string[] callers = [CALLER_METHODS];
                foreach (var name in callers)
                {
                    var handle = Find(name);
                    foreach (var request in new[] { Find("emptyRequest").Invoke(null, [])!, Pair(1, 2, 0, 2, 3, 0) })
                    {
                        var dispatcher = new Dispatcher(request);
                        var pending = (Task<int>)handle.Invoke(null, [dispatcher, request])!;
                        await dispatcher.Entered.Task.WaitAsync(Timeout);
                        Require(dispatcher.Calls == 1 && !pending.IsCompleted, "Handle must await its one Invoke");
                        dispatcher.Result.SetResult(42);
                        Require(await pending.WaitAsync(Timeout) == 42, "Handle did not return the Invoke result");
                    }

                    // A failure in the first acquisition leaves its faulting release unused.
                    await Reject<DivideByZeroException>(handle, Pair(0, 2, 1, 2, 3, 0));
                    // Release of the first item precedes and can prevent the second acquisition.
                    await Reject<OverflowException>(handle, Pair(1, 2, 1, 0, 3, 0));
                    await Reject<DivideByZeroException>(handle, Pair(1, 2, 0, 0, 3, 1));
                    // Distinct operation faults reveal iteration order.
                    await Reject<DivideByZeroException>(handle, Pair(1, 0, 0, 2, int.MaxValue, 0));
                    await Reject<OverflowException>(handle, Pair(2, int.MaxValue, 0, 1, 0, 0));
                    // First release supersedes its operation fault. A final release prevents Invoke too.
                    await Reject<OverflowException>(handle, Pair(1, 0, 1, 0, 3, 0));
                    await Reject<OverflowException>(handle, Pair(1, 2, 0, 2, 3, 1));
                }
                Console.WriteLine("per-item owned scopes passed");
            }

            static async Task Reject<T>(MethodInfo handle, object request) where T : Exception
            {
                var dispatcher = new Dispatcher(request);
                try
                {
                    await ((Task<int>)handle.Invoke(null, [dispatcher, request])!).WaitAsync(Timeout);
                    throw new Exception("expected a scoped fault");
                }
                catch (T) { }
                Require(dispatcher.Calls == 0, "a fault must prevent Invoke");
            }
        }

        sealed class Dispatcher(object expected) : IActorDispatcher
        {
            public int Calls;
            public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource<int> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                Calls++;
                if (route.Key != "Demo.Worker" || typeof(TResult) != typeof(int) || !ReferenceEquals(expected, message))
                    throw new Exception("Invoke must retain the original request and target");
                Entered.SetResult();
                return (Task<TResult>)(object)Result.Task;
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
