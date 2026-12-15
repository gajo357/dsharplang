using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorHelperInterBatchDataTests
{
    private const string Module = """
        module Demo
        type Request { includeFirst: bool
            firstItem: int
            firstOpen: int
            firstCleanup: int
            firstWriterCleanup: int
            secondOpen: int
            secondDivisor: int
            secondItem: int
            secondCleanup: int
            writerCleanup: int
            stamp: int }
        fn request(includeFirst: bool, firstItem: int, firstOpen: int, firstCleanup: int, firstWriterCleanup: int, secondOpen: int,
            secondDivisor: int, secondItem: int, secondCleanup: int, writerCleanup: int, stamp: int): Request {
            Request { includeFirst = includeFirst
                firstItem = firstItem
                firstOpen = firstOpen
                firstCleanup = firstCleanup
                firstWriterCleanup = firstWriterCleanup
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
        let firstItems = using reader = openReader(message.firstOpen, message.firstCleanup) { await reader.first(message.firstItem) }
        for item in firstItems { using writer = openWriter(item, message.firstWriterCleanup) { await writer.write(item) } }
        """;
    private const string ReadSecond = """
        let (secondItems, stamp) = using reader = openReader(message.secondOpen, message.secondCleanup) { await reader.second(message.secondDivisor, message.secondItem, message.stamp) }
        """;
    private const string LoopSecond = "for item in secondItems { using writer = openWriter(item, message.writerCleanup) { await writer.write(item) } }";
    private const string Guard = "if stamp < 0 { return stamp } else { () }";
    private const string Second = ReadSecond + "\n" + Guard + "\n" + LoopSecond;
    private const string CommonGuard = "if message.stamp == 101 { return message.stamp } else { () }";
    private const string Data = """
        let nextOpen = if message.secondOpen == 99 { 2 } else { message.secondOpen }
        let shouldStop = message.stamp == 101 && nextOpen == 0
        """;
    private const string Guarded = CommonGuard + "\n" + Second;
    private const string DerivedGuard = "if shouldStop { return message.stamp } else { () }";
    private static readonly string Required = Second.Replace("openReader(message.secondOpen",
        "openReader(nextOpen", StringComparison.Ordinal);
    private static readonly string WithData = Data + "\n" + DerivedGuard + "\n" + Required;

    private static string Select(string batch, bool inThen = true) => inThen
        ? "if message.includeFirst {\n" + batch + "\n} else { () }"
        : "if message.includeFirst == false { () } else {\n" + batch + "\n}";

    private static string Helper(string name, string first, string second = Second,
        string invocation = "await Invoke<Worker>(message)") => $$"""

        actor {{name}} {
            async finish(marker: int, message: Request): int {
                {{first}}
                {{second}}
                {{invocation}}
            }
            Handle(message: Request): int { await finish(2, message) }
        }
        """;


    [Fact]
    public async Task ReleasedFirstBatchAllowsPureInputsForGuardAndRequiredReader()
    {
        const string path = "actor-helper-inter-batch-data.ds";
        var optional = Select(First);
        var controls = DSharpCompiler.Compile(Module + Helper("ThenControl", optional, Guarded) +
            Helper("ElseControl", Select(First, inThen: false), Guarded), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected both common guard controls: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(Module +
            Helper("ThenCaller", optional, WithData) + Helper("ElseCaller", Select(First, inThen: false), WithData), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected common pure inputs before the guard and required reader: {string.Join("; ", compiled.Diagnostics)}");

        (string Helper, string Code)[] rejected =
        [
            (Helper("Bad", optional, WithData.Replace("if message.secondOpen == 99 { 2 } else { message.secondOpen }",
                "identity(message.secondOpen)", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", optional, WithData.Replace("if message.secondOpen == 99 { 2 } else { message.secondOpen }",
                "await later(message.secondOpen)", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", optional, WithData.Replace("if message.secondOpen == 99 { 2 } else { message.secondOpen }",
                "await Invoke<Worker>(message)", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", optional, Data + "\nlet escaped = firstItems\n" + DerivedGuard + "\n" + Required), "DS2007"),
            (Helper("Bad", optional, WithData.Replace("in secondItems", "in [nextOpen]", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", optional, WithData.Replace("return message.stamp", "return identity(nextOpen)", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", optional, Data + "\n" + DerivedGuard), "DS2047"),
            (Helper("Bad", optional, Data + "\n" + DerivedGuard + "\n" + Select(Required)), "DS2047"),
            (Helper("Bad", optional, WithData, "await Invoke<Worker>(message with { stamp = nextOpen })"), "DS2047"),
            (Helper("Bad", optional, Data + "\n" + DerivedGuard + "\n" + DerivedGuard + "\n" + Required), "DS2047")
        ];
        foreach (var (source, code) in rejected)
        {
            var result = DSharpCompiler.Compile(Module + source, path);
            Assert.True(result.CSharp is null && result.Diagnostics.Any(diagnostic =>
                diagnostic.Code == code && diagnostic.Path == path),
                $"Expected located {code}: {source}{Environment.NewLine}{string.Join("; ", result.Diagnostics)}");
        }

        var callers = new[] { "ThenCaller", "ElseCaller" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-helper-inter-batch-data-");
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
            Assert.Contains("inter-batch immutable data passed", output);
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
            throw new TimeoutException("Generated inter-batch immutable data host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated inter-batch immutable data host failed: {output}");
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
            static object Request(bool includeFirst = true, int firstItem = 3, int firstOpen = 1, int firstCleanup = 0, int firstWriterCleanup = 0,
                int secondOpen = 1, int secondDivisor = 2, int secondItem = 5, int secondCleanup = 0,
                int writerCleanup = 0, int stamp = 1) =>
                Find("request").Invoke(null, [includeFirst, firstItem, firstOpen, firstCleanup, firstWriterCleanup, secondOpen,
                    secondDivisor, secondItem, secondCleanup, writerCleanup, stamp])!;
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static async Task Main()
            {
                string[] callerNames = [CALLER_METHODS];
                foreach (var name in callerNames)
                {
                    var handle = Find(name);
                    await Accept(handle, Request());
                    await Accept(handle, Request(includeFirst: false, firstOpen: 0, firstCleanup: 1, secondOpen: 99));
                    foreach (var includeFirst in new[] { true, false })
                    {
                        await Return(handle, Request(includeFirst: includeFirst, firstOpen: includeFirst ? 1 : 0,
                            secondOpen: 0, stamp: 101), 101);
                        await Accept(handle, Request(includeFirst: includeFirst, firstOpen: includeFirst ? 1 : 0,
                            secondOpen: 99, stamp: 101));
                        await Return(handle, Request(includeFirst: includeFirst, firstOpen: includeFirst ? 1 : 0,
                            writerCleanup: 1, stamp: -19), -19);
                    }

                    await Reject<DivideByZeroException>(handle, Request(firstOpen: 0, firstCleanup: 1, secondOpen: 0, stamp: 101));
                    await Reject<OverflowException>(handle, Request(firstCleanup: 1, firstItem: 0, secondOpen: 0, stamp: 101));
                    await Reject<DivideByZeroException>(handle, Request(firstItem: 0, secondOpen: 0, stamp: 101));
                    await Reject<OverflowException>(handle, Request(firstWriterCleanup: 1, secondOpen: 0, stamp: 101));
                    await Reject<DivideByZeroException>(handle, Request(includeFirst: false, firstOpen: 0, secondOpen: 0));
                    await Reject<OverflowException>(handle, Request(secondDivisor: 0, secondCleanup: 1));
                    await Reject<OverflowException>(handle, Request(writerCleanup: 1));
                    await Reject<DivideByZeroException>(handle, Request(secondOpen: 99, secondItem: 0));
                }
                Console.WriteLine("inter-batch immutable data passed");
            }

            static async Task Return(MethodInfo handle, object request, int expected)
            {
                var dispatcher = new Dispatcher(request);
                var result = (Task<int>)handle.Invoke(null, [dispatcher, request])!;
                Require(await result.WaitAsync(Timeout) == expected && dispatcher.Calls == 0,
                    "the typed outcome must follow release and skip Invoke");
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
