using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorHelperSelectedBatchGuardTests
{
    private const string Module = """
        module Demo
        type Request { includeSecond: bool
            firstItem: int
            firstCleanup: int
            secondOpen: int
            secondDivisor: int
            secondItem: int
            secondCleanup: int
            writerCleanup: int
            stamp: int }
        fn request(includeSecond: bool, firstItem: int, firstCleanup: int, secondOpen: int,
            secondDivisor: int, secondItem: int, secondCleanup: int, writerCleanup: int, stamp: int): Request {
            Request { includeSecond = includeSecond
                firstItem = firstItem
                firstCleanup = firstCleanup
                secondOpen = secondOpen
                secondDivisor = secondDivisor
                secondItem = secondItem
                secondCleanup = secondCleanup
                writerCleanup = writerCleanup
                stamp = stamp }
        }
        fn identity(value: int): int { value }
        async fn later(value: int): int { value }
        resource Reader(seed: int, cleanup: int) {
            async first(item: int): List<int> { [await later(item)] }
            async second(divisor: int, item: int, stamp: int): (List<int>, int) {
                ([seed / await later(divisor), item], stamp)
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openReader(divisor: int, cleanup: int): Reader { Reader(84 / divisor, cleanup) }
        resource Writer(seed: int, cleanup: int) {
            async write(item: int): Unit {
                let checked = seed / await later(item)
                ()
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openWriter(item: int, cleanup: int): Writer { Writer(84 / item, cleanup) }
        actor Worker { Handle(message: Request): int { message.firstItem } }
        """;

    private const string First = """
        let firstItems = using reader = openReader(1, message.firstCleanup) { await reader.first(message.firstItem) }
        for item in firstItems { using writer = openWriter(item, 0) { await writer.write(item) } }
        """;
    private const string Read = """
        let (secondItems, stamp) = using reader = openReader(message.secondOpen, message.secondCleanup) { await reader.second(message.secondDivisor, message.secondItem, message.stamp) }
        """;
    private const string Loop = "for item in secondItems { using writer = openWriter(item, message.writerCleanup) { await writer.write(item) } }";
    private const string Guard = "if stamp < 0 { return stamp } else { () }";
    private const string InvertedGuard = "if stamp >= 0 { () } else { return stamp }";
    private const string GuardedBatch = Read + "\n" + Guard + "\n" + Loop;

    private static string Select(string batch, bool inThen = true) => inThen
        ? "if message.includeSecond {\n" + batch + "\n} else { () }"
        : "if message.includeSecond == false { () } else {\n" + batch + "\n}";

    private static string Helper(string name, string second, string invocation = "await Invoke<Worker>(message)") => $$"""

        actor {{name}} {
            async finish(marker: int, message: Request): int {
                {{First}}
                {{second}}
                {{invocation}}
            }
            Handle(message: Request): int { await finish(2, message) }
        }
        """;

    [Fact]
    public async Task SelectedReaderCanReturnAfterReleaseAndBeforeItsWriters()
    {
        const string path = "actor-helper-selected-batch-guard.ds";
        var controls = DSharpCompiler.Compile(Module +
            Helper("SelectedControl", Select(Read + "\n" + Loop)) + Helper("UnconditionalControl", GuardedBatch), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected selected unguarded and unconditional guarded helpers: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(Module +
            Helper("ThenCaller", Select(GuardedBatch)) +
            Helper("ElseCaller", Select(Read + "\n" + InvertedGuard + "\n" + Loop, inThen: false)), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected checked guard after the selected reader releases: {string.Join("; ", compiled.Diagnostics)}");

        (string Helper, string Code)[] rejected =
        [
            (Helper("Bad", Select(GuardedBatch.Replace("stamp < 0", "identity(stamp) < 0", StringComparison.Ordinal))), "DS2047"),
            (Helper("Bad", Select(GuardedBatch.Replace("return stamp", "return identity(stamp)", StringComparison.Ordinal))), "DS2047"),
            (Helper("Bad", Select(Read + "\n" + Guard + "\n" + Guard + "\n" + Loop)), "DS2047"),
            (Helper("Bad", Select(GuardedBatch.Replace("in secondItems", "in firstItems", StringComparison.Ordinal))), "DS2047"),
            (Helper("Bad", Select(GuardedBatch).Replace("\n} else { () }",
                "\n} else { let extra = message.firstItem\n () }", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", Select(GuardedBatch.Replace("await writer.write(item)",
                "let answer = await Invoke<Worker>(message)\n await writer.write(item)", StringComparison.Ordinal))), "DS2047"),
            (Helper("Bad", Select(GuardedBatch), "await Invoke<Worker>(message with { stamp = stamp })"), "DS2007"),
            (Helper("Bad", Select(GuardedBatch), "await Invoke<Worker>(message with { stamp = 0 })"), "DS2047")
        ];
        foreach (var (source, code) in rejected)
        {
            var result = DSharpCompiler.Compile(Module + source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected located {code}: {string.Join("; ", result.Diagnostics)}");
        }

        var callers = new[] { "ThenCaller", "ElseCaller" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-helper-selected-batch-guard-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            var handles = string.Join(", ", callers.Select(actor => $"\"{actor.ImplementationName}\""));
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                Host.Replace("CALLER_METHODS", handles, StringComparison.Ordinal));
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
            Assert.Contains("selected batch guard passed", output);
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
            throw new TimeoutException("Generated selected batch guard host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated selected batch guard host failed: {output}");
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

            static MethodInfo Find(string name) => Methods.Single(method => method.Name == name);
            static object Request(bool includeSecond = true, int firstItem = 3, int firstCleanup = 0,
                int secondOpen = 1, int secondDivisor = 2, int secondItem = 5, int secondCleanup = 0,
                int writerCleanup = 0, int stamp = 1) =>
                Find("request").Invoke(null, [includeSecond, firstItem, firstCleanup, secondOpen,
                    secondDivisor, secondItem, secondCleanup, writerCleanup, stamp])!;
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static async Task Main()
            {
                string[] callerNames = [CALLER_METHODS];
                foreach (var name in callerNames)
                {
                    var handle = Find(name);
                    await Accept(handle, Request());
                    await Accept(handle, Request(includeSecond: false, secondOpen: 0, stamp: -19));

                    var request = Request(secondItem: 0, writerCleanup: 1, stamp: -19);
                    var dispatcher = new Dispatcher(request);
                    var early = (Task<int>)handle.Invoke(null, [dispatcher, request])!;
                    Require(await early.WaitAsync(Timeout) == -19 && dispatcher.Calls == 0,
                        "a released selection must return its own value and skip its writers and Invoke");

                    await Reject<OverflowException>(handle, Request(firstCleanup: 1, secondOpen: 0, stamp: -19));
                    await Reject<DivideByZeroException>(handle, Request(firstItem: 0, secondCleanup: 1, stamp: -19));
                    await Reject<DivideByZeroException>(handle, Request(secondOpen: 0, secondCleanup: 1, stamp: -19));
                    await Reject<DivideByZeroException>(handle, Request(secondDivisor: 0, stamp: -19));
                    await Reject<OverflowException>(handle, Request(secondDivisor: 0, secondCleanup: 1, stamp: -19));
                    await Reject<OverflowException>(handle, Request(secondCleanup: 1, stamp: -19));
                    await Reject<DivideByZeroException>(handle, Request(secondItem: 0));
                    await Reject<OverflowException>(handle, Request(writerCleanup: 1));
                }
                Console.WriteLine("selected batch guard passed");
            }

            static async Task Accept(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var pending = (Task<int>)handle.Invoke(null, [dispatcher, request])!;
                await dispatcher.Entered.Task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 1 && !pending.IsCompleted, "Handle must await one Invoke");
                dispatcher.Result.SetResult(42);
                Require(await pending.WaitAsync(Timeout) == 42, "Handle did not return the Invoke result");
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
                Require(dispatcher.Calls == 0, "a scoped fault must prevent Invoke");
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
