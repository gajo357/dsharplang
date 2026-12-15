using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorHelperSequentialBatchTests
{
    private const string Module = """
        module Demo
        type BatchWork { skip: bool
            first: int
            second: int
            readOpen: int
            readCleanup: int
            writeCleanup: int
            reject: int }
        type Page { items: List<int> }
        type Request { primary: BatchWork
            secondary: BatchWork
            fallback: List<int> }
        fn batch(skip: bool, first: int, second: int, readOpen: int, readCleanup: int,
            writeCleanup: int, reject: int): BatchWork {
            BatchWork { skip = skip
                first = first
                second = second
                readOpen = readOpen
                readCleanup = readCleanup
                writeCleanup = writeCleanup
                reject = reject }
        }
        fn request(primary: BatchWork, secondary: BatchWork): Request {
            Request { primary = primary
                secondary = secondary
                fallback = [0] }
        }
        async fn later(value: int): int { value }
        resource Reader(seed: int, cleanup: int) {
            async read(skip: bool, first: int, second: int): List<int> {
                if skip { [] } else { [seed / await later(first), second] }
            }
            async page(skip: bool, first: int, second: int): Page {
                Page { items = if skip { [] } else { [seed / await later(first), second] } }
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openReader(divisor: int, cleanup: int): Reader { Reader(84 / divisor, cleanup) }
        resource Writer(seed: int, cleanup: int) {
            async write(item: int, reject: int): Unit {
                let value = if item == reject { 0 } else { item }
                let checked = seed / await later(value)
                ()
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openWriter(item: int, cleanup: int): Writer { Writer(84 / item, cleanup) }
        actor Worker { Handle(message: Request): int { message.primary.first } }
        async fn relay(marker: int, message: Request): int { await Invoke<Worker>(message) }
        """;

    private const string Direct = "await Invoke<Worker>(message)";
    private const string Relay = "await relay(2, message)";
    private static readonly string First = Read("primary", "primaryItems") + "\n" + Loop("primary", "primaryItems");
    private static readonly string Second = Read("secondary", "secondaryItems") + "\n" + Loop("secondary", "secondaryItems");

    private static readonly string GuardedFirst = Read("primary", "primaryItems") +
        "\nif message.primary.first < 0 { return 99 } else { () }\n" + Loop("primary", "primaryItems");
    private static readonly string ProjectedSecond = Read("secondary", "page", "page") + "\n" + Loop("secondary", "page.items");

    private static string Read(string batch, string items, string operation = "read") => $$"""
        let {{items}} = using reader = openReader(message.{{batch}}.readOpen, message.{{batch}}.readCleanup) { await reader.{{operation}}(message.{{batch}}.skip, message.{{batch}}.first, message.{{batch}}.second) }
        """;

    private static string Loop(string batch, string items) => $$"""
        for item in {{items}} {
            using writer = openWriter(item, message.{{batch}}.writeCleanup) {
                await writer.write(item, message.{{batch}}.reject)
            }
        }
        """;

    private static string Handler(string name, string first, string second, string result = Relay) => $$"""

        actor {{name}} { Handle(message: Request): int {
            {{first}}
            {{second}}
            {{result}}
        } }
        """;

    private static string Helper(string name, string first, string second, string result = Direct,
        string entry = "await finish(2, message)") => $$"""

        actor {{name}} {
            async finish(marker: int, message: Request): int {
                {{first}}
                {{second}}
                {{result}}
            }
            Handle(message: Request): int { {{entry}} }
        }
        """;

    [Fact]
    public async Task AwaitedHelperCompletesEachBatchBeforeTheNextReaderAndInvoke()
    {
        const string path = "actor-helper-sequential-batches.ds";
        var controls = DSharpCompiler.Compile(Module + Handler("DirectControl", First, Second, Direct) +
            Handler("RelayControl", First, ProjectedSecond) + Helper("SingleControl", First, ""), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0 && controls.RequiresRuntime,
            $"Expected direct, ordinary relay and single-helper controls: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(Module + Helper("ListCaller", First, Second) +
            Helper("FieldCaller", GuardedFirst, ProjectedSecond), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected two independently checked batches in each helper: {string.Join("; ", compiled.Diagnostics)}");

        (string Handler, string Code)[] rejected =
        [
            (Helper("Bad", First.Replace("in primaryItems", "in message.fallback", StringComparison.Ordinal), Second), "DS2047"),
            (Helper("Bad", First, Second.Replace("in secondaryItems", "in primaryItems", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", First, Loop("secondary", "primaryItems")), "DS2047"),
            (Helper("Bad", Read("primary", "primaryItems") + "\nfor item in primaryItems { () }", Second), "DS2047"),
            (Helper("Bad", First.Replace("await writer.write(item, message.primary.reject)",
                "let ignored = await Invoke<Worker>(message)\n ()", StringComparison.Ordinal), Second), "DS2047"),
            (Helper("Bad", First, "using writer = openWriter(2, 0) { await writer.write(2, 3) }"), "DS2047"),
            (Helper("Bad", First, Second + "\n" + Read("secondary", "thirdItems") + "\n" + Loop("secondary", "thirdItems")), "DS2047"),
            (Helper("Bad", First, "let secondaryItems = message.fallback\n" + Loop("secondary", "secondaryItems")), "DS2047"),
            (Helper("Bad", First, Read("secondary", "secondaryItems") + "\nlet alias = secondaryItems\n" + Loop("secondary", "alias")), "DS2047"),
            (Helper("Bad", First, Second, "await Invoke<Worker>(message with { fallback = [] })"), "DS2047"),
            (Helper("Bad", First, Second, entry: "await finish(message.primary.first, message)"), "DS2047"),
            (Helper("Bad", First, Second, entry: "await finish(2, message with { fallback = [] })"), "DS2047"),
            (Helper("Bad", First, Second.Replace("await reader.read", "reader.read", StringComparison.Ordinal)), "DS2041")
        ];
        foreach (var (source, code) in rejected)
        {
            var result = DSharpCompiler.Compile(Module + source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected located {code} for unchecked helper batch sequencing: {string.Join("; ", result.Diagnostics)}");
        }

        var callers = new[] { "ListCaller", "FieldCaller" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-helper-sequential-batches-");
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
            Assert.Contains("actor helper sequential batches passed", output);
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
            throw new TimeoutException("Generated sequential batch relay host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated sequential batch relay host failed: {output}");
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
            static object Batch(bool skip = false, int first = 2, int second = 3,
                int readOpen = 1, int readCleanup = 0, int writeCleanup = 0, int reject = 28) =>
                Find("batch").Invoke(null, [skip, first, second, readOpen, readCleanup, writeCleanup, reject])!;
            static object Request(object primary, object secondary) =>
                Find("request").Invoke(null, [primary, secondary])!;
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static async Task Main()
            {
                string[] callerNames = [CALLER_METHODS];
                foreach (var name in callerNames)
                {
                    var handle = Find(name);
                    var primary = Batch();
                    var secondary = Batch(first: 3, second: 5, reject: 42);
                    var empty = Batch(skip: true, first: 0, writeCleanup: 1);
                    await Accept(handle, Request(primary, secondary));
                    await Accept(handle, Request(empty, secondary));
                    await Accept(handle, Request(primary, empty));
                    await Accept(handle, Request(empty, empty));

                    var laterAcquisitionFault = Batch(readOpen: 0, readCleanup: 1);
                    var laterCleanupFault = Batch(first: 3, readCleanup: 1, reject: 42);
                    await Reject<DivideByZeroException>(handle, Request(Batch(readOpen: 0, readCleanup: 1), laterCleanupFault));
                    await Reject<OverflowException>(handle, Request(Batch(readCleanup: 1), laterAcquisitionFault));
                    await Reject<DivideByZeroException>(handle, Request(Batch(reject: 42), laterCleanupFault));
                    await Reject<DivideByZeroException>(handle, Request(Batch(reject: 3), laterCleanupFault));
                    await Reject<OverflowException>(handle, Request(Batch(writeCleanup: 1), laterAcquisitionFault));

                    await Reject<DivideByZeroException>(handle, Request(primary, laterAcquisitionFault));
                    await Reject<OverflowException>(handle, Request(primary, Batch(first: 3, second: 0, readCleanup: 1)));
                    await Reject<DivideByZeroException>(handle, Request(primary, Batch(first: 3, second: 5)));
                    await Reject<OverflowException>(handle, Request(primary, Batch(first: 3, second: 5, writeCleanup: 1)));
                }
                var guarded = Find(callerNames[1]);
                var stop = Request(Batch(first: -2, writeCleanup: 1), Batch(readOpen: 0));
                var dispatcher = new Dispatcher(stop);
                var early = (Task<int>)guarded.Invoke(null, [dispatcher, stop])!;
                Require(await early.WaitAsync(Timeout) == 99 && dispatcher.Calls == 0,
                    "the checked guard must skip both batches after reader release");
                await Reject<OverflowException>(guarded, Request(Batch(first: -2, readCleanup: 1), Batch(readOpen: 0)));
                Console.WriteLine("actor helper sequential batches passed");
            }

            static async Task Accept(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var pending = (Task<int>)handle.Invoke(null, [dispatcher, request])!;
                await dispatcher.Entered.Task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 1 && !pending.IsCompleted, "Handle must await its one Invoke");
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
