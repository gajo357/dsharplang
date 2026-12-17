using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class BatchCompletedResultTests
{
    private const string Module = """
        module Demo
        type Source { | Primary(int)
            | Archive(int) }
        type Item { primary: bool
            source: Source
            primaryInput: int
            archiveInput: int
            expected: int
            readerCleanup: int
            writerOpen: int
            writerCleanup: int
            refuse: bool }
        type Request { items: List<Item> }
        fn item(primary: bool, primaryInput: int, archiveInput: int, expected: int,
            readerCleanup: int, writerOpen: int, writerCleanup: int, refuse: bool): Item {
            let origin = if primary { Source.Primary(primaryInput) } else { Source.Archive(archiveInput) }
            Item { primary = primary
                source = origin
                primaryInput = primaryInput
                archiveInput = archiveInput
                expected = expected
                readerCleanup = readerCleanup
                writerOpen = writerOpen
                writerCleanup = writerCleanup
                refuse = refuse }
        }
        fn empty(): Request { Request { items = [] } }
        fn pair(first: Item, second: Item): Request { Request { items = [first, second] } }
        fn reply(): Result<int, string> { Success(37) }
        fn refused(result: Result<int, string>, expected: string): bool {
            match result {
                Success(_) => false
                Error(error) => error == expected
            }
        }
        fn unchecked(flag: bool): bool { flag }
        async fn later(value: int): int { value }
        resource Primary(cleanup: int) {
            async read(divisor: int, refuse: bool): Result<int, string> {
                let value = 84 / await later(divisor)
                if refuse { Error("primary reader refused") } else { Success(value) }
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        resource Archive(cleanup: int) {
            async read(divisor: int, refuse: bool): Result<int, string> {
                let value = 120 / await later(divisor)
                if refuse { Error("archive reader refused") } else { Success(value) }
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        resource Writer(value: int, cleanup: int) {
            async write(expected: int): Unit {
                let valid = if value == expected { 1 } else { 0 }
                let checked = 1 / await later(valid)
                ()
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openWriter(value: int, divisor: int, cleanup: int): Writer {
            let checked = 1 / divisor
            Writer(value, cleanup)
        }
        actor Worker { Handle(message: Request): Result<int, string> { Success(42) } }
        async fn relay(marker: int, message: Request): Result<int, string> { await Invoke<Worker>(message) }
        """;

    private const string Conditional = """
        if item.primary {
            using reader = Primary(item.readerCleanup) { await reader.read(item.primaryInput, item.refuse) }
        } else {
            using reader = Archive(item.readerCleanup) { await reader.read(item.archiveInput, item.refuse) }
        }
        """;
    private const string Matched = """
        match item.source {
            Source.Primary(input) => using reader = Primary(item.readerCleanup) { await reader.read(input, item.refuse) }
            Source.Archive(input) => using reader = Archive(item.readerCleanup) { await reader.read(input, item.refuse) }
        }
        """;
    private const string Propagate = "let value = selected?";
    private const string Direct = "await Invoke<Worker>(message)";
    private const string Relay = "await relay(2, message)";

    private static string Handler(string name, string reader, string entry, string propagation = Propagate) => $$"""

        actor {{name}} { Handle(message: Request): Result<int, string> {
            for item in message.items {
                let selected = {{reader}}
                let observed = match selected {
                    Success(value) => value
                    Error(_) => 0
                }
                {{propagation}}
                using writer = openWriter(if value == observed { observed } else { 0 }, item.writerOpen, item.writerCleanup) {
                    await writer.write(item.expected)
                }
            }
            {{entry}}
        } }
        """;

    [Fact]
    public async Task NamedReaderResultIsInspectedAndPropagatedAfterRelease()
    {
        const string path = "batch-completed-result.ds";
        var compiled = DSharpCompiler.Compile(Module + Handler("ConditionalCaller", Conditional, Direct) +
            Handler("MatchedCaller", Matched, Relay), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected named results of both selected reader forms to compile: {string.Join("; ", compiled.Diagnostics)}");

        (string Source, string Code)[] rejected =
        [
            (Handler("Bad", Conditional, Direct, "let alias = selected\nlet value = alias?"), "DS2047"),
            (Handler("Bad", Matched, Relay, "let unrelated: Result<int, string> = Success(observed)\nlet value = unrelated?"), "DS2047"),
            (Handler("Bad", Conditional.Replace("if item.primary", "if unchecked(item.primary)", StringComparison.Ordinal), Direct), "DS2047"),
            (Handler("Bad", Matched.Replace("await reader.read(input, item.refuse)",
                "let ignored = await Invoke<Worker>(message)\n await reader.read(input, item.refuse)", StringComparison.Ordinal), Relay), "DS2047"),
            (Handler("Bad", Matched, "await relay(2, message with { items = [] })"), "DS2047")
        ];
        foreach (var (source, code) in rejected)
        {
            var result = DSharpCompiler.Compile(Module + source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code} for unchecked batch Result propagation: {string.Join("; ", result.Diagnostics)}");
        }

        await AssertGeneratedExecution(compiled, path, "ConditionalCaller", "MatchedCaller");
    }

    [Fact]
    public async Task NamedSingleReaderResultFeedsTheLaterWriterAfterRelease()
    {
        const string path = "batch-named-reader-result.ds";
        const string reader = """

            resource Reader(cleanup: int) {
                async read(divisor: int, primary: bool, refuse: bool): Result<int, string> {
                    let numerator = if primary { 84 } else { 120 }
                    let value = numerator / await later(divisor)
                    if refuse {
                        Error(if primary { "primary reader refused" } else { "archive reader refused" })
                    } else { Success(value) }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            """;
        const string scope = "using reader = Reader(item.readerCleanup) { " +
            "await reader.read(if item.primary { item.primaryInput } else { item.archiveInput }, item.primary, item.refuse) }";
        var module = Module + reader;
        var compiled = DSharpCompiler.Compile(module + Handler("DirectCaller", scope, Direct) +
            Handler("RelayCaller", scope, Relay), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected the named single reader result to feed a new writer: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Handler("Bad", scope, Direct, "let alias = selected\nlet value = alias?"),
            Handler("Bad", scope, Relay, "let unrelated: Result<int, string> = Success(observed)\nlet value = unrelated?"),
            Handler("Bad", scope.Replace("Reader(item.readerCleanup)",
                "Reader(if unchecked(item.primary) { item.readerCleanup } else { 0 })", StringComparison.Ordinal), Direct),
            Handler("Bad", scope.Replace("item.primary, item.refuse",
                "item.primary, (await Invoke<Worker>(message))? == 0", StringComparison.Ordinal), Relay),
            Handler("Bad", scope, "await relay(2, message with { items = [] })")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(module + source, path);
            Assert.True(result.CSharp is null && result.Diagnostics.Any(diagnostic =>
                diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership diagnostic: {source}{Environment.NewLine}{string.Join("; ", result.Diagnostics)}");
        }

        await AssertGeneratedExecution(compiled, path, "DirectCaller", "RelayCaller");
    }

    private static async Task AssertGeneratedExecution(Compilation compiled, string path, params string[] callerNames)
    {
        var callers = callerNames.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory($"dsharp-{Path.GetFileNameWithoutExtension(path)}-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            var names = string.Join(", ", callers.Select(actor => $"\"{actor.ImplementationName}\""));
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                Host.Replace("CALLER_METHODS", names, StringComparison.Ordinal));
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
            Assert.Contains("Completed batch results passed", output);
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
            throw new TimeoutException("Generated completed batch result host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated completed batch result host failed: {output}");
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
            static object Call(string method, params object[] args) => Find(method).Invoke(null, args)!;
            static object Result(Task task) => task.GetType().GetProperty("Result")!.GetValue(task)!;
            static Task Start(MethodInfo handle, object request, Dispatcher dispatcher) =>
                (Task)handle.Invoke(null, [dispatcher, request])!;
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static object Primary(int input = 2, int expected = 42, int readerCleanup = 0,
                int writerOpen = 1, int writerCleanup = 0, bool refuse = false) =>
                Call("item", true, input, 0, expected, readerCleanup, writerOpen, writerCleanup, refuse);
            static object Archive(int input = 2, int expected = 60, int readerCleanup = 0,
                int writerOpen = 1, int writerCleanup = 0, bool refuse = false) =>
                Call("item", false, 0, input, expected, readerCleanup, writerOpen, writerCleanup, refuse);

            static async Task Main()
            {
                foreach (var name in new[] { CALLER_METHODS })
                {
                    var handle = Find(name);
                    await Succeed(handle, Call("empty"));
                    await Succeed(handle, Call("pair", Primary(), Archive()));
                    await Succeed(handle, Call("pair", Archive(), Primary()));
                    var laterFault = Primary(input: 0);
                    await Refuse(handle, Call("pair", Primary(refuse: true, writerOpen: 0), laterFault), "primary reader refused");
                    await Refuse(handle, Call("pair", Archive(refuse: true, writerOpen: 0), laterFault), "archive reader refused");

                    await Reject<DivideByZeroException>(handle, Call("pair", Primary(input: 0), Archive()));
                    await Reject<DivideByZeroException>(handle, Call("pair", Primary(), Archive(input: 0)));
                    await Reject<OverflowException>(handle, Call("pair", Primary(input: 0, readerCleanup: 1), Archive()));
                    await Reject<OverflowException>(handle, Call("pair", Archive(readerCleanup: 1, writerOpen: 0), laterFault));
                    await Reject<OverflowException>(handle, Call("pair", Archive(readerCleanup: 1, refuse: true, writerOpen: 0), laterFault));
                    await Reject<DivideByZeroException>(handle, Call("pair", Primary(writerOpen: 0, writerCleanup: 1), laterFault));
                    await Reject<OverflowException>(handle, Call("pair", Primary(expected: 0, writerCleanup: 1), laterFault));
                }
                Console.WriteLine("Completed batch results passed");
            }

            static async Task Succeed(MethodInfo handle, object request)
            {
                var reply = Call("reply");
                var dispatcher = new Dispatcher(request);
                var task = Start(handle, request, dispatcher);
                await dispatcher.Entered.Task.WaitAsync(Timeout);
                Require(!task.IsCompleted, "The selected batch did not await Invoke.");
                dispatcher.Reply.SetResult(reply);
                await task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 1 && ReferenceEquals(reply, Result(task)), "The awaited Invoke result changed.");
            }

            static async Task Refuse(MethodInfo handle, object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var task = Start(handle, request, dispatcher);
                await task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("refused", Result(task), expected), "The original typed refusal did not stop the batch after release.");
            }

            static async Task Reject<T>(MethodInfo handle, object request) where T : Exception
            {
                var dispatcher = new Dispatcher(request);
                try { await Start(handle, request, dispatcher).WaitAsync(Timeout); }
                catch (T)
                {
                    Require(dispatcher.Calls == 0, "Failed selected reading reached Invoke.");
                    return;
                }
                throw new Exception($"Expected {typeof(T).Name}.");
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
                    throw new Exception("Invoke must forward the original request and route");
                Entered.SetResult();
                return (TResult)await Reply.Task;
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
