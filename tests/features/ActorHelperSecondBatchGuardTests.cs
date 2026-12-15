using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorHelperSecondBatchGuardTests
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
        type Window { values: (List<int>, int) }
        type BatchPage { window: Window }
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
        fn identity(value: int): int { value }
        fn reply(): Result<int, string> { Success(42) }
        fn isRejected(result: Result<int, string>): bool {
            match result { Success(_) => false
                Error(reason) => reason == "batch rejected" }
        }
        fn isSuccess(result: Result<int, string>, expected: int): bool {
            match result { Success(value) => value == expected
                Error(_) => false }
        }
        async fn later(value: int): int { value }
        async fn materialize(seed: int, skip: bool, first: int, second: int): List<int> {
            if skip { [] } else { [seed / await later(first), second] }
        }
        resource Reader(seed: int, cleanup: int) {
            async read(skip: bool, first: int, second: int): List<int> {
                if skip { [] } else { [seed / await later(first), second] }
            }
            async page(skip: bool, first: int, second: int): Page {
                Page { items = if skip { [] } else { [seed / await later(first), second] } }
            }
            async projected(skip: bool, first: int, second: int, reject: int): (BatchPage, int) {
                let items = await materialize(seed, skip, first, second)
                (BatchPage { window = Window { values = (items, reject / 2) } }, seed)
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openReader(divisor: int, cleanup: int): Reader { Reader(84 / divisor, cleanup) }
        resource Writer(seed: int, cleanup: int) {
            async writeChecked(item: int, reject: int, origin: int): Unit {
                let value = if item == reject || origin <= 0 { 0 } else { item }
                let checked = seed / await later(value)
                ()
            }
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
        actor Worker { Handle(message: Request): Result<int, string> { Success(message.primary.first) } }
        """;

    private const string Direct = "await Invoke<Worker>(message)";
    private const string Guard = "if primaryOrigin < 0 { return Success(99) } else { () }";
    private const string Refuse = "if secondaryLimit < 0 { return Error(\"batch rejected\") } else { () }";
    private const string Complete = "if secondaryLimit != 0 { () } else { return Success(secondaryOrigin) }";
    private const string SecondAccess = "let (secondaryItems, secondaryLimit) = secondaryPage.window.values";

    private static readonly string First = Read("primary") + "\n" + Loop("primary");
    private static readonly string ProjectedFirst = Project("primary") + "\n" + Guard + "\n" + ProjectedLoop("primary");
    private static readonly string ProjectedSecond = Project("secondary") + "\n" + ProjectedLoop("secondary");

    private static string Read(string batch) => $$"""
        let {{batch}}Items = using reader = openReader(message.{{batch}}.readOpen, message.{{batch}}.readCleanup) { await reader.read(message.{{batch}}.skip, message.{{batch}}.first, message.{{batch}}.second) }
        """;

    private static string Project(string batch) => $$"""
        let ({{batch}}Page, {{batch}}Origin) = using reader = openReader(message.{{batch}}.readOpen, message.{{batch}}.readCleanup) { await reader.projected(message.{{batch}}.skip, message.{{batch}}.first, message.{{batch}}.second, message.{{batch}}.reject) }
        let ({{batch}}Items, {{batch}}Limit) = {{batch}}Page.window.values
        """;

    private static string Loop(string batch) => $$"""
        for item in {{batch}}Items {
            using writer = openWriter(item, message.{{batch}}.writeCleanup) {
                await writer.write(item, message.{{batch}}.reject)
            }
        }
        """;

    private static string ProjectedLoop(string batch) => $$"""
        for item in {{batch}}Items {
            using writer = openWriter(item, message.{{batch}}.writeCleanup) {
                await writer.writeChecked(item, {{batch}}Limit, {{batch}}Origin)
            }
        }
        """;

    private static string GuardedSecond(string guard) => Project("secondary") + "\n" + guard + "\n" + ProjectedLoop("secondary");

    private static string Handler(string name, string result) => $$"""

        actor {{name}} { Handle(message: Request): Result<int, string> {
            {{First}}
            {{GuardedSecond(Refuse)}}
            {{result}}
        } }
        """;

    private static string Helper(string name, string first, string second, string result = Direct,
        string entry = "await finish(2, message)") => $$"""

        actor {{name}} {
            async finish(marker: int, message: Request): Result<int, string> {
                {{first}}
                {{second}}
                {{result}}
            }
            Handle(message: Request): Result<int, string> { {{entry}} }
        }
        """;

    [Fact]
    public async Task AwaitedHelperReturnsTypedOutcomesAfterItsSecondReaderReleases()
    {
        const string path = "actor-helper-second-batch-guard.ds";
        var controls = DSharpCompiler.Compile(Module + Handler("DirectControl", Direct) +
            Helper("UnguardedControl", First, ProjectedSecond) +
            Helper("FirstGuardControl", ProjectedFirst, ProjectedSecond), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0 && controls.RequiresRuntime,
            $"Expected direct, unguarded helper and first-guard controls: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(Module + Helper("RefusalCaller", First, GuardedSecond(Refuse)) +
            Helper("SuccessCaller", ProjectedFirst, GuardedSecond(Complete)), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected both typed guards after the second reader releases: {string.Join("; ", compiled.Diagnostics)}");

        (string Handler, string Code)[] rejected =
        [
            (Helper("Bad", First, GuardedSecond(Refuse.Replace("secondaryLimit < 0", "identity(secondaryLimit) < 0", StringComparison.Ordinal))), "DS2047"),
            (Helper("Bad", First, GuardedSecond(Refuse.Replace("else { () }", "else { let copy = secondaryLimit\n () }", StringComparison.Ordinal))), "DS2047"),
            (Helper("Bad", First, GuardedSecond(Complete.Replace("Success(secondaryOrigin)", "reply()", StringComparison.Ordinal))), "DS2047"),
            (Helper("Bad", First, GuardedSecond(Refuse + "\n" + Complete)), "DS2047"),
            (Helper("Bad", First, ProjectedSecond + "\n" + Refuse), "DS2047"),
            (Helper("Bad", First, Project("secondary") + "\n" + Refuse), "DS2047"),
            (Helper("Bad", First, GuardedSecond(Refuse).Replace("in secondaryItems", "in primaryItems", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", First, GuardedSecond(Refuse).Replace("in secondaryItems", "in message.fallback", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", First, GuardedSecond(Refuse).Replace(SecondAccess,
                "let alias = secondaryPage\n" + SecondAccess.Replace("secondaryPage", "alias", StringComparison.Ordinal), StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", First, GuardedSecond(Refuse).Replace("await writer.writeChecked(item, secondaryLimit, secondaryOrigin)",
                "let ignored = " + Direct + "\n ()", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", First, GuardedSecond(Refuse), "await Invoke<Worker>(message with { fallback = [] })"), "DS2047"),
            (Helper("Bad", First, GuardedSecond(Refuse), entry: "await finish(message.primary.first, message)"), "DS2047"),
            (Helper("Bad", First, GuardedSecond(Refuse), entry: "await finish(2, message with { fallback = [] })"), "DS2047"),
            (Helper("Bad", First, GuardedSecond(Refuse).Replace("await reader.projected", "reader.projected", StringComparison.Ordinal)), "DS2041")
        ];
        foreach (var (source, code) in rejected)
        {
            var result = DSharpCompiler.Compile(Module + source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected located {code} for unchecked second batch guard: {string.Join("; ", result.Diagnostics)}");
        }

        var callers = new[] { "RefusalCaller", "SuccessCaller" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-helper-second-batch-guard-");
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
            Assert.Contains("actor helper second batch guards passed", output);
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
            throw new TimeoutException("Generated helper second batch projection host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated helper second batch projection host failed: {output}");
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
                    var secondary = Batch(first: 3, second: 5, reject: 28);
                    var projectedPrimary = name == callerNames[1];
                    var empty = Batch(skip: true, first: 0, writeCleanup: 1);
                    await Accept(handle, Request(primary, secondary));
                    await Accept(handle, Request(empty, secondary));
                    await Accept(handle, Request(primary, empty));
                    await Accept(handle, Request(empty, empty));

                    var laterAcquisitionFault = Batch(readOpen: 0, readCleanup: 1);
                    var laterCleanupFault = Batch(first: 3, readCleanup: 1, reject: 42);
                    await Reject<DivideByZeroException>(handle, Request(Batch(readOpen: 0, readCleanup: 1), laterCleanupFault));
                    await Reject<OverflowException>(handle, Request(Batch(readCleanup: 1), laterAcquisitionFault));
                    await Reject<DivideByZeroException>(handle, Request(Batch(reject: projectedPrimary ? 84 : 42), laterCleanupFault));
                    await Reject<DivideByZeroException>(handle, Request(Batch(reject: projectedPrimary ? 6 : 3), laterCleanupFault));
                    await Reject<OverflowException>(handle, Request(Batch(writeCleanup: 1), laterAcquisitionFault));

                    await Reject<DivideByZeroException>(handle, Request(primary, laterAcquisitionFault));
                    await Reject<OverflowException>(handle, Request(primary, Batch(first: 3, second: 0, readCleanup: 1)));
                    await Reject<DivideByZeroException>(handle, Request(primary, Batch(first: 3, second: 5, reject: 56)));
                    await Reject<OverflowException>(handle, Request(primary, Batch(first: 3, second: 5, reject: 56, writeCleanup: 1)));
                    await Reject<DivideByZeroException>(handle, Request(primary, Batch(first: 3, second: 5, reject: 10)));
                    await Reject<DivideByZeroException>(handle, Request(primary, Batch(first: 3, second: 5, readOpen: -1)));
                }
                var refused = Find(callerNames[0]);
                var completed = Find(callerNames[1]);
                var primaryGood = Batch();
                var wouldRefuse = Batch(reject: -2, second: 0, writeCleanup: 1);
                var wouldComplete = Batch(reject: 0, readOpen: 2, second: 0, writeCleanup: 1);
                var rejection = await FinishWithoutInvoke(refused, Request(primaryGood, wouldRefuse));
                Require((bool)Find("isRejected").Invoke(null, [rejection])!, "the second guard must preserve the typed refusal");
                var earlySuccess = await FinishWithoutInvoke(completed, Request(primaryGood, wouldComplete));
                Require((bool)Find("isSuccess").Invoke(null, [earlySuccess, 42])!, "the second guard must return the reader's projected origin");
                var firstEarly = await FinishWithoutInvoke(completed,
                    Request(Batch(readOpen: -1, writeCleanup: 1), Batch(readOpen: 0)));
                Require((bool)Find("isSuccess").Invoke(null, [firstEarly, 99])!, "the first guard must still precede the second reader");

                await Reject<OverflowException>(completed, Request(Batch(readOpen: -1, readCleanup: 1), Batch(readOpen: 0)));
                await Reject<OverflowException>(refused, Request(primaryGood, Batch(reject: -2, readCleanup: 1)));
                await Reject<OverflowException>(completed, Request(primaryGood, Batch(reject: 0, readCleanup: 1)));
                await Reject<OverflowException>(refused, Request(Batch(writeCleanup: 1), wouldRefuse));
                Console.WriteLine("actor helper second batch guards passed");
            }

            static Task Start(MethodInfo handle, object request, Dispatcher dispatcher) =>
                (Task)handle.Invoke(null, [dispatcher, request])!;

            static object GetResult(Task task) => task.GetType().GetProperty("Result")!.GetValue(task)!;

            static async Task Accept(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await dispatcher.Entered.Task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 1 && !pending.IsCompleted, "helper must await its one Invoke");
                var reply = Find("reply").Invoke(null, null)!;
                dispatcher.Reply.SetResult(reply);
                await pending.WaitAsync(Timeout);
                Require(ReferenceEquals(GetResult(pending), reply), "the helper must return the exact Invoke reply");
            }

            static async Task<object> FinishWithoutInvoke(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0, "a guarded result must skip Invoke");
                return GetResult(pending);
            }

            static async Task Reject<T>(MethodInfo handle, object request) where T : Exception
            {
                var dispatcher = new Dispatcher(request);
                try
                {
                    await Start(handle, request, dispatcher).WaitAsync(Timeout);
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
            public TaskCompletionSource<object> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public async Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                Calls++;
                if (route.Key != "Demo.Worker" || !ReferenceEquals(expected, message))
                    throw new Exception("Invoke must retain the original request and target");
                Entered.SetResult();
                return (TResult)await Reply.Task;
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
