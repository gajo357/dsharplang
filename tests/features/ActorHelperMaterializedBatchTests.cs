using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorHelperMaterializedBatchTests
{
    private const string Module = """
        module Demo
        type Request { skip: bool
            first: int
            second: int
            readOpen: int
            readCleanup: int
            writeCleanup: int
            reject: int }
        type Page { items: List<int> }
        fn request(skip: bool, first: int, second: int, readOpen: int, readCleanup: int,
            writeCleanup: int, reject: int): Request {
            Request { skip = skip
                first = first
                second = second
                readOpen = readOpen
                readCleanup = readCleanup
                writeCleanup = writeCleanup
                reject = reject }
        }
        fn reply(): Result<int, string> { Success(42) }
        fn isRefused(result: Result<int, string>): bool {
            match result { Success(_) => false
                Error(reason) => reason == "item refused" }
        }
        fn isGuarded(result: Result<int, string>): bool {
            match result { Success(value) => value == 99
                Error(_) => false }
        }
        fn uncheckedList(first: int, second: int): List<int> { [first, second] }
        fn identity(value: int): int { value }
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
            async write(item: int, reject: int): Result<Unit, string> {
                let divisor = if item < 0 { 0 } else { item }
                let checked = seed / await later(divisor)
                if item == reject { Error("item refused") } else { Success() }
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openWriter(item: int, cleanup: int): Writer { Writer(84 / item, cleanup) }
        actor Worker { Handle(message: Request): Result<int, string> { Success(message.first) } }
        async fn relay(marker: int, message: Request): Result<int, string> { await Invoke<Worker>(message) }
        """;

    private const string Materialize = """
        let items = using reader = openReader(message.readOpen, message.readCleanup) { await reader.read(message.skip, message.first, message.second) }
        """;

    private const string Page = "let page = using reader = openReader(message.readOpen, message.readCleanup) { await reader.page(message.skip, message.first, message.second) }";
    private const string Operation = "(await writer.write(item, message.reject))?";
    private const string Writer = "using writer = openWriter(item, message.writeCleanup) { " + Operation + " }";
    private const string Loop = "for item in items { " + Writer + " }";
    private const string Projected = "for item in page.items { " + Writer + " }";
    private const string Invoke = "await Invoke<Worker>(message)";
    private const string Guard = "if message.first < 0 { return Success(99) } else { () }";

    private static string Actor(string name, string binding = Materialize, string loop = Loop, string result = Invoke) => $$"""

        actor {{name}} { Handle(message: Request): Result<int, string> {
            {{binding}}
            {{loop}}
            {{result}}
        } }
        """;

    private static string Helper(string name, string binding = Materialize, string loop = Loop, string guard = "",
        string result = Invoke, string entry = "await finish(2, message)") => $$"""

        actor {{name}} {
            async finish(marker: int, message: Request): Result<int, string> {
                {{binding}}
                {{guard}}
                {{loop}}
                {{result}}
            }
            Handle(message: Request): Result<int, string> { {{entry}} }
        }
        """;

    [Fact]
    public async Task AwaitedHelperProcessesReleasedBatchBeforeOriginalInvoke()
    {
        const string path = "actor-helper-materialized-batch.ds";
        var controls = DSharpCompiler.Compile(Module + Actor("Direct") +
            Actor("Relay", Page, Projected, "await relay(2, message)") +
            Helper("Fixed", loop: Writer.Replace("item", "message.second", StringComparison.Ordinal)), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0 && controls.RequiresRuntime,
            $"Expected direct, ordinary relay and fixed helper controls: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(Module + Helper("ListHelper") +
            Helper("PageHelper", Page, Projected, Guard), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected one checked materialized batch inside each helper: {string.Join("; ", compiled.Diagnostics)}");
        var callers = new[] { "ListHelper", "PageHelper" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        (string Handler, string Code)[] invalid =
        [
            (Helper("Bad", binding: "let items = uncheckedList(message.first, message.second)"), "DS2047"),
            (Helper("Bad", binding: Materialize.Replace("await reader.read", "reader.read", StringComparison.Ordinal)), "DS2041"),
            (Helper("Bad", loop: Loop.Replace("in items", "in [message.first, message.second]", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", loop: Loop.Replace("in items", "in uncheckedList(message.first, message.second)", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", binding: Materialize + "\nlet alias = items", loop: Loop.Replace("in items", "in alias", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", loop: Loop.Replace(Operation, "let ignored = " + Invoke + "\n ()", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", loop: "for item in items { () }"), "DS2047"),
            (Helper("Bad", loop: Loop + "\n" + Loop), "DS2047"),
            (Helper("Bad", result: "await Invoke<Worker>(message with { first = message.first })"), "DS2047"),
            (Helper("Bad", entry: "await finish(2, message with { first = message.first })"), "DS2047"),
            (Helper("Bad", entry: "await finish(identity(2), message)"), "DS2047"),
            (Helper("Bad", loop: Loop.Replace("await writer.write", "writer.write", StringComparison.Ordinal)), "DS2041")
        ];
        foreach (var (handler, code) in invalid)
        {
            var rejected = DSharpCompiler.Compile(Module + handler, path);
            Assert.Null(rejected.CSharp);
            Assert.True(rejected.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code} in checked helper batch: {string.Join("; ", rejected.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-helper-materialized-batch-");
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
            Assert.Contains("actor helper materialized batch passed", output);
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
            throw new TimeoutException("Generated materialized batch host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated materialized batch host failed: {output}");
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
            static object Request(bool skip = false, int first = 2, int second = 3,
                int readOpen = 1, int readCleanup = 0, int writeCleanup = 0, int reject = 2) =>
                Find("request").Invoke(null, [skip, first, second, readOpen, readCleanup, writeCleanup, reject])!;
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static async Task Main()
            {
                string[] callerNames = [CALLER_METHODS];
                foreach (var name in callerNames)
                {
                    var handle = Find(name);
                    await Accept(handle, Request(skip: true, first: 0, second: 0, writeCleanup: 1));
                    // Rejecting the input 2 proves that the writer receives the materialized value 42.
                    await Accept(handle, Request());

                    var firstRefusal = await FinishWithoutInvoke(handle, Request(reject: 42, second: 0));
                    var laterRefusal = await FinishWithoutInvoke(handle, Request(reject: 3));
                    Require((bool)Find("isRefused").Invoke(null, [firstRefusal])!, "first refusal must skip a faulting second acquisition");
                    Require((bool)Find("isRefused").Invoke(null, [laterRefusal])!, "second refusal must return after writer release");

                    await Reject<DivideByZeroException>(handle, Request(readOpen: 0, readCleanup: 1));
                    await Reject<DivideByZeroException>(handle, Request(first: 0));
                    await Reject<OverflowException>(handle, Request(first: 0, readCleanup: 1));
                    await Reject<OverflowException>(handle, Request(second: 0, readCleanup: 1));
                    await Reject<DivideByZeroException>(handle, Request(second: 0));
                    await Reject<DivideByZeroException>(handle, Request(second: -3));
                    await Reject<OverflowException>(handle, Request(second: 0, writeCleanup: 1));
                    await Reject<OverflowException>(handle, Request(reject: 42, writeCleanup: 1));
                }

                var page = Find(callerNames[1]);
                var guarded = await FinishWithoutInvoke(page, Request(first: -2, second: 0, writeCleanup: 1));
                Require((bool)Find("isGuarded").Invoke(null, [guarded])!, "guard must skip the batch after releasing the reader");
                await Reject<OverflowException>(page, Request(first: -2, readCleanup: 1));
                Console.WriteLine("actor helper materialized batch passed");
            }

            static Task Start(MethodInfo handle, object request, Dispatcher dispatcher) =>
                (Task)handle.Invoke(null, [dispatcher, request])!;

            static object GetResult(Task task) => task.GetType().GetProperty("Result")!.GetValue(task)!;

            static async Task Accept(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await dispatcher.Entered.Task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 1 && !pending.IsCompleted, "helper must await one Invoke after the batch");
                var reply = Find("reply").Invoke(null, null)!;
                dispatcher.Reply.SetResult(reply);
                await pending.WaitAsync(Timeout);
                Require(ReferenceEquals(GetResult(pending), reply), "helper must forward the exact Invoke reply");
            }

            static async Task<object> FinishWithoutInvoke(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0, "early outcome must skip Invoke");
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
