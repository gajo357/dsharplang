using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class BatchWriterReleasedResultTests
{
    private const string Module = """
        module Demo
        type Request { first: int
            second: int
            decline: int
            readOpen: int
            readCleanup: int
            writerOpen: int
            writerCleanup: int }
        fn request(first: int, second: int, decline: int, readOpen: int,
            readCleanup: int, writerOpen: int, writerCleanup: int): Request {
            Request { first = first
                second = second
                decline = decline
                readOpen = readOpen
                readCleanup = readCleanup
                writerOpen = writerOpen
                writerCleanup = writerCleanup }
        }
        fn identity(value: int): int { value }
        fn unrelated(item: int): Result<Unit, string> { Success() }
        fn reply(): Result<int, string> { Success(42) }
        fn declined(result: Result<int, string>): bool {
            match result {
                Success(_) => false
                Error(reason) => reason == "writer declined"
            }
        }
        async fn later(value: int): int { value }
        resource Reader(seed: int, cleanup: int) {
            async read(first: int, second: int): List<int> {
                if seed > 0 { [await later(first), second] } else { [] }
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        resource Writer(seed: int, cleanup: int) {
            async put(item: int, decline: int): Result<Unit, string> {
                let valid = seed / await later(item)
                if item == decline { Error("writer declined") } else { Success() }
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openReader(divisor: int, cleanup: int): Reader { Reader(84 / divisor, cleanup) }
        fn openWriter(divisor: int, cleanup: int): Writer { Writer(84 / divisor, cleanup) }
        actor Worker { Handle(message: Request): Result<int, string> { Success(message.first) } }
        """;

    private const string Read = "let items = using reader = openReader(message.readOpen, message.readCleanup) { await reader.read(message.first, message.second) }";
    private const string Open = "using writer = openWriter(message.writerOpen, message.writerCleanup)";
    private const string Write = "await writer.put(item, message.decline)";
    private const string Inside = Open + " { (" + Write + ")? }";
    private const string Outside = "(" + Open + " { " + Write + " })?";
    private const string Named = "let written = " + Open + " { " + Write + " }\nwritten?";
    private const string Invoke = "await Invoke<Worker>(message)";
    private const string RelayInvoke = "await relay(2, message)";
    private const string Relay = """

        async fn relay(marker: int, message: Request): Result<int, string> { await Invoke<Worker>(message) }
        """;

    private static string Batch(string writer, string source = "items") =>
        "for item in " + source + " { " + writer + " }";

    private static string Direct(string name, string writer = Outside, string result = Invoke) => $$"""

        actor {{name}} { Handle(message: Request): Result<int, string> {
            {{Read}}
            {{Batch(writer)}}
            {{result}}
        } }
        """;

    private static string Helper(string name, string writer = Outside, string source = "items",
        string read = Read, string result = Invoke) => $$"""

        actor {{name}} {
            async finish(marker: int, message: Request): Result<int, string> {
                {{read}}
                {{Batch(writer, source)}}
                {{result}}
            }
            Handle(message: Request): Result<int, string> { await finish(2, message) }
        }
        """;

    [Fact]
    public async Task BatchWriterRefusalPropagatesOnlyAfterTheWriterReleases()
    {
        const string path = "batch-writer-released-result.ds";
        var controls = DSharpCompiler.Compile(Module + Direct("DirectControl", Inside) +
            Helper("HelperControl", Inside), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected both inside-scope controls: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(Module + Direct("DirectCaller") + Helper("HelperCaller"), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected a checked Unit writer result after its scope releases: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Direct("Bad", Outside.Replace("openWriter(message.writerOpen",
                "openWriter(identity(message.writerOpen)", StringComparison.Ordinal)),
            Direct("Bad", Outside.Replace(Write, "let ignored = " + Invoke + "\n" + Write, StringComparison.Ordinal)),
            Direct("Bad", "unrelated(item)?"),
            Helper("Bad", "()"),
            Helper("Bad", source: "[message.first]"),
            Helper("Bad", source: "alias", read: Read + "\nlet alias = items"),
            Helper("Bad", result: "await Invoke<Worker>(message with { first = 0 })")
        ];
        AssertOwnershipErrors(Module, path, rejected);
        await AssertGeneratedExecution(compiled, path, "DirectCaller", "HelperCaller");
    }

    [Fact]
    public async Task NamedBatchWriterRefusalPropagatesOnlyAfterTheWriterReleases()
    {
        const string path = "batch-writer-named-result.ds";
        var module = Module + Relay;
        var controls = DSharpCompiler.Compile(module + Direct("DirectControl") + Helper("HelperControl") +
            Direct("RelayControl", result: RelayInvoke), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected all three inline controls: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(module + Direct("DirectCaller", Named) +
            Helper("HelperCaller", Named) + Direct("RelayCaller", Named, RelayInvoke), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected checked propagation of the named writer result: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Direct("Bad", Named.Replace("written?", "let alias = written\nalias?", StringComparison.Ordinal)),
            Direct("Bad", Named.Replace("written?", "unrelated(item)?", StringComparison.Ordinal)),
            Direct("Bad", Named.Replace("openWriter(message.writerOpen",
                "openWriter(identity(message.writerOpen)", StringComparison.Ordinal)),
            Helper("Bad", Named.Replace("writer.put(item,", "writer.put((" + Invoke + ")?,", StringComparison.Ordinal)),
            Helper("Bad", Named, source: "[message.first]"),
            Direct("Bad", Named, "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        await AssertGeneratedExecution(compiled, path, "DirectCaller", "HelperCaller", "RelayCaller");
    }

    [Fact]
    public async Task SelectedBatchWriterResultPropagatesAfterTheChosenWriterReleases()
    {
        const string path = "batch-writer-selected-result.ds";
        const string primary = "using writer = openWriter(if item > 3 { 0 } else { message.writerOpen }, message.writerCleanup) { await writer.put(item, message.decline) }";
        const string alternate = "using writer = openWriter(if item <= 3 { 0 } else { message.writerOpen }, message.writerCleanup) { await writer.put(item, message.decline) }";
        var conditional = $$"""
            let written = if item <= 3 { {{primary}} } else { {{alternate}} }
            written?
            """;
        var matched = $$"""
            let written = match item {
                low when low <= 3 => {{primary.Replace("item", "low", StringComparison.Ordinal)}}
                _ => {{alternate}}
            }
            written?
            """;
        var module = Module + Relay;
        var controls = DSharpCompiler.Compile(module + Direct("DirectControl", Named) + Helper("HelperControl", Named) +
            Direct("RelayControl", Named, RelayInvoke), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected all three named single-writer controls: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(module + Direct("DirectCaller", conditional) +
            Helper("HelperCaller", matched) + Direct("RelayCaller", matched, RelayInvoke), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected propagation of a checked selection's released writer result: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Direct("Bad", conditional.Replace("written?", "let alias = written\nalias?", StringComparison.Ordinal)),
            Direct("Bad", conditional.Replace("if item <= 3", "if identity(item) <= 3", StringComparison.Ordinal)),
            Direct("Bad", conditional.Replace(alternate, "unrelated(item)", StringComparison.Ordinal)),
            Helper("Bad", matched.Replace("when low <= 3", "when identity(low) <= 3", StringComparison.Ordinal)),
            Helper("Bad", matched.Replace("writer.put(low,", "writer.put((" + Invoke + ")?,", StringComparison.Ordinal)),
            Helper("Bad", matched, source: "[message.first]"),
            Direct("Bad", matched, "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        await AssertGeneratedExecution(compiled, path, "DirectCaller", "HelperCaller", "RelayCaller");
    }

    [Fact]
    public async Task ReleasedBatchWriterResultGatesTheNextItemScope()
    {
        const string path = "batch-writer-followup.ds";
        const string first = Open + " { " + Write + " }";
        const string second = "using writer = openWriter(if item <= 3 { 0 } else { message.writerOpen }, message.writerCleanup) { " + Write + " }";
        const string followup = "using audit = openWriter(if item == message.decline { 0 } else { message.writerOpen }, if message.decline == 2 { 1 } else { 0 }) { (await audit.put(item, message.decline))? }";
        var conditional = $$"""
            let written = if item <= 3 { {{first}} } else { {{second}} }
            written?
            """;
        var matched = $$"""
            let written = match item {
                low when low <= 3 => {{first.Replace("item", "low", StringComparison.Ordinal)}}
                _ => {{second}}
            }
            written?
            """;
        var module = Module + Relay;
        var controls = DSharpCompiler.Compile(module + Direct("DirectControl", Named) + Helper("HelperControl", conditional) +
            Direct("RelayControl", matched, RelayInvoke), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected all three terminal propagation controls: {string.Join("; ", controls.Diagnostics)}");

        var namedFollowup = Named + "\n" + followup;
        var selectedFollowup = matched + "\n" + followup;
        var compiled = DSharpCompiler.Compile(module + Direct("DirectCaller", namedFollowup) +
            Helper("HelperCaller", conditional + "\n" + followup) + Direct("RelayCaller", selectedFollowup, RelayInvoke), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected the released writer result to gate the next scope: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Direct("Bad", namedFollowup.Replace("written?", "let alias = written\nalias?", StringComparison.Ordinal)),
            Direct("Bad", namedFollowup.Replace("written?", "unrelated(item)?", StringComparison.Ordinal)),
            Direct("Bad", namedFollowup.Replace("writer.put(item,", "writer.put((" + Invoke + ")?,", StringComparison.Ordinal)),
            Helper("Bad", selectedFollowup.Replace("audit.put(item,", "audit.put((" + Invoke + ")?,", StringComparison.Ordinal)),
            Helper("Bad", selectedFollowup, source: "[message.first]"),
            Helper("Bad", selectedFollowup.Replace(followup, "()", StringComparison.Ordinal)),
            Direct("Bad", selectedFollowup, "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        const string followupFailure = "await Reject<OverflowException>(handle, Request(second: 0, decline: 2));";
        await AssertGeneratedExecution(compiled, path, ["DirectCaller", "HelperCaller", "RelayCaller"], followupFailure);
    }

    [Fact]
    public async Task ReleasedReaderResultSuppliesTheWholeWriterBatch()
    {
        const string path = "named-batch-source.ds";
        const string reader = """

            resource ResultReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<List<int>, string> {
                    if seed < 0 { Error("reader declined") }
                    else { if seed > 0 { Success([await later(first), second]) } else { Success([]) } }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openResultReader(divisor: int, cleanup: int): ResultReader { ResultReader(84 / divisor, cleanup) }
            fn readerDeclined(result: Result<int, string>): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == "reader declined"
                }
            }
            fn otherBatch(): Result<List<int>, string> { Success([1]) }
            """;
        const string scope = "using reader = openResultReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string inline = "let items = (" + scope + ")?";
        const string named = "let received = " + scope + "\nlet items = received?";
        static string Actor(string name, string read, string result = Invoke, string source = "items",
            string writer = Outside) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{read}}
                {{Batch(writer, source)}}
                {{result}}
            } }
            """;
        var module = Module + Relay + reader;
        var controls = DSharpCompiler.Compile(module + Actor("DirectControl", inline) +
            Actor("RelayControl", inline, RelayInvoke), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected both inline reader controls: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Actor("DirectCaller", named) +
            Actor("RelayCaller", named, RelayInvoke), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected the original released reader result to supply the checked batch: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Actor("Bad", named.Replace("let items", "let alias = received\nlet items", StringComparison.Ordinal)
                .Replace("= received?", "= alias?", StringComparison.Ordinal)),
            Actor("Bad", named + "\nlet alias = items", result: RelayInvoke, source: "alias"),
            Actor("Bad", named.Replace("received?", "otherBatch()?", StringComparison.Ordinal)),
            Actor("Bad", named, source: "[message.first]"),
            Actor("Bad", named.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,",
                StringComparison.Ordinal), RelayInvoke),
            Actor("Bad", named, writer: Inside.Replace("writer.put(item,", "writer.put((" + Invoke + ")?,",
                StringComparison.Ordinal)),
            Actor("Bad", named, writer: "()"),
            Actor("Bad", named, "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        const string readerChecks = """
            var refused = Request(readOpen: -1, writerOpen: 0);
            var dispatcher = new Dispatcher(refused);
            var pending = Start(handle, refused, dispatcher);
            await pending.WaitAsync(Timeout);
            Require(dispatcher.Calls == 0 && (bool)Call("readerDeclined", Result(pending)),
                "reader refusal must skip writer acquisition and Invoke");
            await Reject<OverflowException>(handle, Request(readOpen: -1, readCleanup: 1, writerOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["DirectCaller", "RelayCaller"], readerChecks);
    }

    [Fact]
    public async Task SelectedReaderResultSuppliesTheWholeWriterBatch()
    {
        const string path = "selected-batch-source.ds";
        const string reader = """

            resource SelectedReader(seed: int, cleanup: int) {
                async read(first: int, second: int, refusal: string): Result<List<int>, string> {
                    if seed < 0 { Error(refusal) }
                    else { if seed > 0 { Success([await later(first), second]) } else { Success([]) } }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openSelectedReader(divisor: int, cleanup: int): SelectedReader { SelectedReader(84 / divisor, cleanup) }
            fn readerDeclined(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            fn unrelatedBatch(): Result<List<int>, string> { Success([1]) }
            """;
        const string primary = "using reader = openSelectedReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second, \"primary reader declined\") }";
        const string archive = "using reader = openSelectedReader(message.first, message.readCleanup)" +
            " { await reader.read(message.second, message.first, \"archive reader declined\") }";
        const string selector = "message.decline == 99";
        var conditional = $$"""
            if {{selector}} { {{archive}} } else { {{primary}} }
            """;
        var matched = $$"""
            match {{selector}} {
                true => {{archive}}
                false => {{primary}}
            }
            """;
        const string propagate = "let items = outcome?";
        static string Actor(string name, string selected, string result = Invoke, string source = "items",
            string propagation = propagate) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                let outcome = {{selected}}
                {{propagation}}
                {{Batch(Outside, source)}}
                {{result}}
            } }
            """;
        var module = Module + Relay + reader;
        var controls = DSharpCompiler.Compile(module + Actor("DirectControl", primary) +
            Actor("RelayControl", primary, RelayInvoke), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected both single reader controls: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Actor("DirectConditional", conditional) +
            Actor("RelayConditional", conditional, RelayInvoke) + Actor("DirectMatch", matched) +
            Actor("RelayMatch", matched, RelayInvoke), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected both checked selections to supply the writer batch: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Actor("Bad", conditional, propagation: "let alias = outcome\nlet items = alias?"),
            Actor("Bad", matched, RelayInvoke, source: "alias", propagation: propagate + "\nlet alias = items"),
            Actor("Bad", matched.Replace(archive, "unrelatedBatch()", StringComparison.Ordinal)),
            Actor("Bad", conditional.Replace(selector, "identity(message.decline) == 99", StringComparison.Ordinal), RelayInvoke),
            Actor("Bad", matched.Replace("await reader.read(message.second,", "await reader.read((" + Invoke + ")?,",
                StringComparison.Ordinal), RelayInvoke),
            Actor("Bad", conditional, "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        const string selectionChecks = """
            await Accept(handle, Request(readOpen: 0, decline: 99));
            await Accept(handle, Request(first: 0, readOpen: 99, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 0, decline: 99, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(readOpen: 0, decline: 99, readCleanup: 1, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -1, decline: 99, readCleanup: 1, writerOpen: 0));
            foreach (var (request, expected) in new[] {
                (Request(readOpen: -1, writerOpen: 0), "primary reader declined"),
                (Request(first: -1, readOpen: 0, decline: 99, writerOpen: 0), "archive reader declined") })
            {
                var dispatcher = new Dispatcher(request);
                var task = Start(handle, request, dispatcher);
                await task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("readerDeclined", Result(task), expected),
                    "the selected reader refusal must skip the writer and Invoke");
            }
            """;
        await AssertGeneratedExecution(compiled, path,
            ["DirectConditional", "RelayConditional", "DirectMatch", "RelayMatch"], selectionChecks);
    }

    [Fact]
    public async Task HelperPropagatesNamedReaderResultBeforeWriterBatch()
    {
        const string path = "helper-named-reader-batch.ds";
        const string reader = """

            resource HelperReader(seed: int, cleanup: int) {
                async read(first: int, second: int, refusal: string): Result<List<int>, string> {
                    if seed < 0 { Error(refusal) }
                    else { if seed > 0 { Success([await later(first), second]) } else { Success([]) } }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openHelperReader(divisor: int, cleanup: int): HelperReader { HelperReader(84 / divisor, cleanup) }
            fn readerDeclined(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            fn unrelatedBatch(): Result<List<int>, string> { Success([1]) }
            """;
        const string primary = "using reader = openHelperReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second, \"primary declined\") }";
        const string archive = "using reader = openHelperReader(message.first, message.readCleanup)" +
            " { await reader.read(message.second, message.first, \"archive declined\") }";
        const string selector = "message.decline == 99";
        var conditional = $"if {selector} {{ {archive} }} else {{ {primary} }}";
        var matched = $$"""
            match {{selector}} {
                true => {{archive}}
                false => {{primary}}
            }
            """;
        static string Named(string scope) => "let outcome = " + scope + "\nlet items = outcome?";
        var module = Module + reader;
        var control = DSharpCompiler.Compile(module +
            Helper("InlineControl", read: "let items = (" + primary + ")?"), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0,
            $"Expected the inline reader control: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Helper("NamedCaller", read: Named(primary)) +
            Helper("ConditionalCaller", read: Named(conditional)) + Helper("MatchCaller", read: Named(matched)), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected each helper to consume its released reader's result: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Helper("Bad", read: Named(primary).Replace("let items = outcome?",
                "let alias = outcome\nlet items = alias?", StringComparison.Ordinal)),
            Helper("Bad", read: Named(matched) + "\nlet alias = items", source: "alias"),
            Helper("Bad", read: Named(conditional), source: "[message.first]"),
            Helper("Bad", read: Named(matched.Replace(archive, "unrelatedBatch()", StringComparison.Ordinal))),
            Helper("Bad", read: Named(conditional.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal))),
            Helper("Bad", read: Named(primary), writer: Inside.Replace("writer.put(item,",
                "writer.put((" + Invoke + ")?,", StringComparison.Ordinal)),
            Helper("Bad", read: Named(primary), result: "await Invoke<Worker>(message with { first = 0 })"),
            Helper("Bad", read: Named(primary)).Replace("await finish(2, message)",
                "await finish(2, message with { first = 0 })", StringComparison.Ordinal),
            Helper("Bad", read: Named(primary)).Replace("await finish(2, message)",
                "await finish(identity(2), message)", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);
        const string readerChecks = """
            async Task ReaderRefusal(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var task = Start(handle, request, dispatcher);
                await task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("readerDeclined", Result(task), expected),
                    "reader refusal must skip writer acquisition and Invoke");
            }
            await ReaderRefusal(Request(readOpen: -1, writerOpen: 0), "primary declined");
            await Reject<OverflowException>(handle, Request(readOpen: -1, readCleanup: 1, writerOpen: 0));

            // Only the conditional and match callers can select the archive.
            if (name != names[0])
            {
                await Accept(handle, Request(readOpen: 0, decline: 99));
                await ReaderRefusal(Request(first: -1, readOpen: 0, decline: 99, writerOpen: 0), "archive declined");
                await Reject<OverflowException>(handle, Request(first: -1, readOpen: 0, decline: 99,
                    readCleanup: 1, writerOpen: 0));
            }
            """;
        await AssertGeneratedExecution(compiled, path, ["NamedCaller", "ConditionalCaller", "MatchCaller"], readerChecks);
    }

    [Fact]
    public async Task NamedReaderResultSuppliesARecordFieldBatch()
    {
        const string path = "named-reader-record-batch.ds";
        const string reader = """

            type Page { items: List<int> }
            type ReadBatch { page: Page }
            resource RecordReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<ReadBatch, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(ReadBatch { page = Page { items = items } })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openRecordReader(divisor: int, cleanup: int): RecordReader { RecordReader(84 / divisor, cleanup) }
            fn readerRefused(result: Result<int, string>): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == "reader refused"
                }
            }
            fn otherBatch(): ReadBatch { ReadBatch { page = Page { items = [1] } } }
            """;
        const string checkedRead = "let outcome = using reader = openRecordReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }\nlet batch = outcome?";
        const string source = "batch.page.items";
        static string Actor(string name, string read = checkedRead, string loopSource = source,
            string result = Invoke) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{read}}
                {{Batch(Outside, loopSource)}}
                {{result}}
            } }
            """;
        var module = Module + Relay + reader;
        var compiled = DSharpCompiler.Compile(module + Actor("DirectCaller") + Actor("RelayCaller", result: RelayInvoke) +
            Helper("HelperCaller", source: source, read: checkedRead), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected the released reader's immutable record to supply the batch: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Actor("Bad", read: checkedRead.Replace("let batch = outcome?", "let alias = outcome\nlet batch = alias?", StringComparison.Ordinal)),
            Actor("Bad", read: checkedRead + "\nlet alias = batch", loopSource: "alias.page.items", result: RelayInvoke),
            Helper("Bad", source: "alias", read: checkedRead + "\nlet alias = batch.page.items"),
            Actor("Bad", loopSource: "otherBatch().page.items"),
            Actor("Bad", read: checkedRead.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Actor("Bad", result: "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        const string readerChecks = """
            var request = Request(readOpen: -1, writerOpen: 0, writerCleanup: 1);
            var dispatcher = new Dispatcher(request);
            var task = Start(handle, request, dispatcher);
            await task.WaitAsync(Timeout);
            Require(dispatcher.Calls == 0 && (bool)Call("readerRefused", Result(task)),
                "the reader refusal must skip writer acquisition and Invoke");
            await Reject<OverflowException>(handle, Request(readOpen: -1, readCleanup: 1, writerOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["DirectCaller", "RelayCaller", "HelperCaller"], readerChecks);
    }

    [Fact]
    public async Task NamedReaderBatchGuardReturnsAfterRelease()
    {
        const string path = "named-batch-return-guard.ds";
        const string reader = """

            type Page { items: List<int> }
            type GuardedBatch { page: Page
                blocked: bool }
            resource GuardedReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<GuardedBatch, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(GuardedBatch { page = Page { items = items }
                            blocked = seed == 42 })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openGuardedReader(divisor: int, cleanup: int): GuardedReader { GuardedReader(84 / divisor, cleanup) }
            fn batchRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string scope = "using reader = openGuardedReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string named = "let outcome = " + scope + "\nlet bundle = outcome?";
        const string guard = "if bundle.blocked { return Error(\"batch declined\") } else { () }";
        const string opposite = "if !bundle.blocked { () } else { return Error(\"batch declined\") }";
        const string source = "bundle.page.items";
        const string guarded = named + "\n" + guard;
        const string inline = "let bundle = (" + scope + ")?\n" + guard;
        static string Actor(string name, string read = guarded, string loopSource = source,
            string result = Invoke) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{read}}
                {{Batch(Outside, loopSource)}}
                {{result}}
            } }
            """;
        var module = Module + Relay + reader;
        var controls = DSharpCompiler.Compile(module + Actor("DirectControl", inline) +
            Helper("HelperControl", read: inline, source: source), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected both inline guard controls: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Actor("DirectCaller") +
            Actor("RelayCaller", named + "\n" + opposite, result: RelayInvoke) +
            Helper("HelperCaller", read: guarded, source: source), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected the checked guard to run before the writer batch: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Actor("Bad", guarded.Replace("let bundle = outcome?",
                "let alias = outcome\nlet bundle = alias?", StringComparison.Ordinal)),
            Helper("Bad", read: guarded + "\nlet alias = bundle.page.items", source: "alias"),
            Actor("Bad", loopSource: "[message.first]"),
            Actor("Bad", guarded.Replace("bundle.blocked", "identity(message.first) == 0", StringComparison.Ordinal),
                result: RelayInvoke),
            Actor("Bad", guarded.Replace("else { () }",
                "else { (using writer = openWriter(message.writerOpen, message.writerCleanup)" +
                " { await writer.put(message.first, message.decline) })? }", StringComparison.Ordinal)),
            Helper("Bad", read: guarded + "\n" + guard, source: source),
            Actor("Bad", guarded.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Actor("Bad", result: "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        const string readerChecks = """
            async Task RefuseBatch(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var task = Start(handle, request, dispatcher);
                await task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("batchRefused", Result(task), expected),
                    "refusal must happen before writer acquisition and Invoke");
            }
            await RefuseBatch(Request(readOpen: 2, writerOpen: 0, writerCleanup: 1), "batch declined");
            await RefuseBatch(Request(readOpen: -1, writerOpen: 0), "reader refused");
            await Reject<OverflowException>(handle, Request(readOpen: 2, readCleanup: 1, writerOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["DirectCaller", "RelayCaller", "HelperCaller"], readerChecks);
    }

    [Fact]
    public async Task NamedReaderTupleSuppliesBatchAndGuard()
    {
        const string path = "named-reader-tuple-batch.ds";
        const string reader = """

            type Page { values: (List<int>, bool) }
            type TupleBatch { page: Page }
            resource TupleReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<TupleBatch, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(TupleBatch { page = Page { values = (items, seed == 42) } })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openTupleReader(divisor: int, cleanup: int): TupleReader { TupleReader(84 / divisor, cleanup) }
            fn batchRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string source = "let outcome = using reader = openTupleReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }\nlet bundle = outcome?";
        const string project = "let (items, blocked) = bundle.page.values";
        const string guard = "if blocked { return Error(\"batch declined\") } else { () }";
        const string read = source + "\n" + project + "\n" + guard;
        static string Actor(string name, string body = read, string loopSource = "items", string result = Invoke) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{body}}
                {{Batch(Outside, loopSource)}}
                {{result}}
            } }
            """;
        var module = Module + Relay + reader;
        var compiled = DSharpCompiler.Compile(module + Actor("DirectCaller") + Actor("RelayCaller", result: RelayInvoke) +
            Helper("HelperCaller", read: read), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected the original reader tuple to supply the guard and writer batch: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Actor("Bad", read.Replace("let bundle = outcome?", "let alias = outcome\nlet bundle = alias?", StringComparison.Ordinal)),
            Actor("Bad", read + "\nlet alias = items", "alias", RelayInvoke),
            Helper("Bad", read: source + "\n" + project + "\nlet (copy, flag) = (items, blocked)\n" + guard, source: "copy"),
            Actor("Bad", loopSource: "[message.first]"),
            Actor("Bad", read.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Actor("Bad", result: "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        const string readerChecks = """
            async Task RefuseBatch(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var task = Start(handle, request, dispatcher);
                await task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("batchRefused", Result(task), expected),
                    "the selected refusal must precede writer acquisition and Invoke");
            }
            await RefuseBatch(Request(readOpen: -1, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(readOpen: 2, writerOpen: 0), "batch declined");
            await Reject<OverflowException>(handle, Request(readOpen: 2, readCleanup: 1, writerOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["DirectCaller", "RelayCaller", "HelperCaller"], readerChecks);
    }

    [Fact]
    public async Task HelperPropagatesNamedSecondReaderBeforeWriterBatch()
    {
        const string path = "named-second-helper-reader.ds";
        const string reader = """

            type SecondPage { values: (List<int>, bool) }
            type SecondBatch { page: SecondPage }
            resource SecondReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<SecondBatch, string> {
                    if seed < 0 { Error("second reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(SecondBatch { page = SecondPage { values = (items, seed == 42) } })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openSecondReader(divisor: int, cleanup: int): SecondReader { SecondReader(84 / divisor, cleanup) }
            fn secondRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string first = """
            let firstItems = using reader = openReader(1, if message.first == 7 { 1 } else { 0 }) { await reader.read(2, 3) }
            for item in firstItems {
                (using writer = openWriter(1, if message.first == 8 { 1 } else { 0 }) { await writer.put(item, 0) })?
            }
            """;
        const string scope = "using reader = openSecondReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string projection = "let (items, blocked) = bundle.page.values";
        const string guard = "if blocked { return Error(\"second batch declined\") } else { () }";
        const string inline = "let bundle = (" + scope + ")?\n" + projection + "\n" + guard;
        const string named = "let outcome = " + scope + "\nlet bundle = outcome?\n" + projection + "\n" + guard;
        const string both = first + "\n" + named;
        var module = Module + reader;
        var controls = DSharpCompiler.Compile(module + Helper("InlineControl", read: first + "\n" + inline) +
            Helper("SingleControl", read: named), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the inline second batch and single named batch controls: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Helper("NamedSecondCaller", read: both), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected the second reader's named result to supply its own writer loop: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Helper("Bad", read: both.Replace("let bundle = outcome?", "let alias = outcome\nlet bundle = alias?",
                StringComparison.Ordinal)),
            Helper("Bad", read: both + "\nlet alias = items", source: "alias"),
            Helper("Bad", read: both, source: "firstItems"),
            Helper("Bad", read: both, source: "[message.first]"),
            Helper("Bad", read: both + "\n" + Batch(Outside)),
            Helper("Bad", read: both.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,",
                StringComparison.Ordinal)),
            Helper("Bad", read: both, result: "await Invoke<Worker>(message with { first = 0 })"),
            Helper("Bad", read: both).Replace("await finish(2, message)", "await finish(identity(2), message)",
                StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);
        const string secondChecks = """
            await Reject<OverflowException>(handle, Request(first: 7, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 8, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(readOpen: -1, readCleanup: 1, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(readOpen: 2, readCleanup: 1, writerOpen: 0));

            async Task RefuseSecond(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var task = Start(handle, request, dispatcher);
                await task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("secondRefused", Result(task), expected),
                    "the second reader result must stop its batch before writer acquisition and Invoke");
            }
            await RefuseSecond(Request(readOpen: -1, writerOpen: 0), "second reader refused");
            await RefuseSecond(Request(readOpen: 2, writerOpen: 0), "second batch declined");
            """;
        await AssertGeneratedExecution(compiled, path, ["NamedSecondCaller"], secondChecks);
    }

    [Fact]
    public async Task HelperCanSkipOrRunTheNamedSecondReaderBatch()
    {
        const string path = "optional-named-second-reader.ds";
        const string reader = """

            type OptionalPage { values: (List<int>, bool) }
            type OptionalBatch { page: OptionalPage }
            resource OptionalReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<OptionalBatch, string> {
                    if seed < 0 { Error("second reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(OptionalBatch { page = OptionalPage { values = (items, seed == 42) } })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openOptionalReader(divisor: int, cleanup: int): OptionalReader { OptionalReader(84 / divisor, cleanup) }
            fn secondRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string first = """
            let firstItems = using reader = openReader(1, if message.first == 7 { 1 } else { 0 }) { await reader.read(2, 3) }
            for item in firstItems {
                (using writer = openWriter(1, if message.first == 8 { 1 } else { 0 }) { await writer.put(item, 0) })?
            }
            """;
        const string scope = "using reader = openOptionalReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string prepare = "\nlet (items, blocked) = bundle.page.values" +
            "\nif blocked { return Error(\"second batch declined\") } else { () }";
        const string named = "let outcome = " + scope + "\nlet bundle = outcome?" + prepare;
        const string inline = "let bundle = (" + scope + ")?" + prepare;
        static string Optional(string name, string read = named, string source = "items", bool skipWhenTrue = true,
            string selector = "message.second == 99", string skip = "()", string result = Invoke)
        {
            var batch = read + "\n" + Batch(Outside, source);
            return $$"""

                actor {{name}} {
                    async finish(marker: int, message: Request): Result<int, string> {
                        {{first}}
                        if {{selector}} {
                            {{(skipWhenTrue ? skip : batch)}}
                        } else {
                            {{(skipWhenTrue ? batch : skip)}}
                        }
                        {{result}}
                    }
                    Handle(message: Request): Result<int, string> { await finish(2, message) }
                }
                """;
        }

        var module = Module + reader;
        var controls = DSharpCompiler.Compile(module + Optional("InlineControl", inline) +
            Helper("RequiredControl", read: first + "\n" + named), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the inline optional and named required batch controls: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Optional("SkipWhenTrue") +
            Optional("RunWhenTrue", skipWhenTrue: false, selector: "message.second != 99"), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected both optional named second batches to compile: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Optional("Bad", read: named.Replace("let bundle = outcome?", "let alias = outcome\nlet bundle = alias?",
                StringComparison.Ordinal)),
            Optional("Bad", read: named + "\nlet alias = items", source: "alias"),
            Optional("Bad", source: "firstItems"),
            Optional("Bad", selector: "identity(message.second) == 99"),
            Optional("Bad", skip: "using writer = openWriter(1, 0) { (await writer.put(1, 0))? }"),
            Optional("Bad", read: named.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Optional("Bad", result: "await Invoke<Worker>(message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        const string optionalChecks = """
            await Accept(handle, Request(second: 99, readOpen: 0, readCleanup: 1, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 7, second: 99, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 8, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(readOpen: 2, readCleanup: 1, writerOpen: 0));

            async Task RefuseSecond(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var task = Start(handle, request, dispatcher);
                await task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("secondRefused", Result(task), expected),
                    "the selected reader refusal must precede writer acquisition and Invoke");
            }
            await RefuseSecond(Request(readOpen: -1, writerOpen: 0), "second reader refused");
            await RefuseSecond(Request(readOpen: 2, writerOpen: 0), "second batch declined");
            """;
        await AssertGeneratedExecution(compiled, path, ["SkipWhenTrue", "RunWhenTrue"], optionalChecks);
    }

    [Fact]
    public async Task HelperPropagatesTheFirstNamedReaderBeforeTheSecondBatch()
    {
        const string path = "named-first-helper-batch.ds";
        const string reader = """

            type BatchPage { values: (List<int>, bool) }
            resource BatchReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<BatchPage, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(BatchPage { values = (items, seed == 42) })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openBatchReader(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            fn batchRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstScope = "using reader = openBatchReader(" +
            "if message.first < 0 { message.first } else { if message.first == 4 { 2 } else { 1 } }, " +
            "if message.first == 7 || message.first < 0 && message.second == 88 { 1 } else { 0 }) { await reader.read(2, 3) }";
        const string firstBatch = """
            let (initialItems, firstBlocked) = firstPage.values
            if firstBlocked { return Error("first batch declined") } else { () }
            for item in initialItems {
                (using writer = openWriter(if message.first == 4 { 0 } else { 1 }, if message.first == 8 { 1 } else { 0 }) {
                    await writer.put(item, if message.first == 9 { 2 } else { 0 })
                })?
            }
            """;
        const string first = "let firstResult = " + firstScope + "\nlet firstPage = firstResult?\n" + firstBatch;
        const string inline = "let firstPage = (" + firstScope + ")?\n" + firstBatch;
        const string second = """
            let secondResult = using reader = openBatchReader(message.readOpen, message.readCleanup) { await reader.read(message.first, message.second) }
            let secondPage = secondResult?
            let (items, secondBlocked) = secondPage.values
            if secondBlocked { return Error("second batch declined") } else { () }
            """;
        static string TwoBatches(string name, string start = first, string end = second, bool optional = false,
            string source = "items", string result = Invoke)
        {
            var batch = end + "\n" + Batch(Outside, source);
            return $$"""

                actor {{name}} {
                    async finish(marker: int, message: Request): Result<int, string> {
                        {{start}}
                        {{(optional ? "if message.second == 99 { () } else {\n" + batch + "\n}" : batch)}}
                        {{result}}
                    }
                    Handle(message: Request): Result<int, string> { await finish(2, message) }
                }
                """;
        }

        var module = Module + reader;
        var controls = DSharpCompiler.Compile(module + TwoBatches("RequiredControl", inline) +
            TwoBatches("OptionalControl", inline, optional: true), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the inline first-stage controls to compile: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + TwoBatches("RequiredCaller") +
            TwoBatches("OptionalCaller", optional: true), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected each named reader to supply a checked batch before Invoke: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            TwoBatches("Bad", first.Replace("let firstPage = firstResult?", "let alias = firstResult\nlet firstPage = alias?",
                StringComparison.Ordinal)),
            TwoBatches("Bad", first.Replace("in initialItems", "in [message.first]", StringComparison.Ordinal)),
            TwoBatches("Bad", source: "initialItems"),
            TwoBatches("Bad", end: second + "\nlet alias = items", source: "alias"),
            TwoBatches("Bad", end: second + "\n" + Batch(Outside)),
            TwoBatches("Bad", first.Replace("reader.read(2, 3)", "reader.read((" + Invoke + ")?, 3)",
                StringComparison.Ordinal)),
            TwoBatches("Bad", result: "await Invoke<Worker>(message with { first = 0 })"),
            TwoBatches("Bad").Replace("await finish(2, message)", "await finish(identity(2), message)",
                StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);
        const string firstChecks = """
            if (name == names[1])
                await Accept(handle, Request(second: 99, readOpen: 0, readCleanup: 1, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 7, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 8, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -1, second: 88, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(readOpen: 2, readCleanup: 1, writerOpen: 0));
            await Refuse(handle, Request(first: 9, readOpen: 0, writerOpen: 0));

            async Task RefuseBatch(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var task = Start(handle, request, dispatcher);
                await task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("batchRefused", Result(task), expected),
                    "a released batch reader's refusal must prevent the following writer and Invoke");
            }
            await RefuseBatch(Request(first: -1, readOpen: 0, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(first: 4, readOpen: 0, writerOpen: 0), "first batch declined");
            await RefuseBatch(Request(readOpen: -1, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(readOpen: 2, writerOpen: 0), "second batch declined");
            """;
        await AssertGeneratedExecution(compiled, path, ["RequiredCaller", "OptionalCaller"], firstChecks);
    }

    [Fact]
    public async Task RelayPropagatesEachNamedReaderBeforeItsOwnWriterBatch()
    {
        const string path = "named-two-batch-relay.ds";
        const string reader = """

            type RelayPage { values: (List<int>, bool) }
            resource RelayReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<RelayPage, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(RelayPage { values = (items, seed == 42) })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openRelayReader(divisor: int, cleanup: int): RelayReader { RelayReader(84 / divisor, cleanup) }
            fn relayBatchRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstScope = "using reader = openRelayReader(" +
            "if message.first < 0 { message.first } else { if message.first == 4 { 2 } else { 1 } }, " +
            "if message.first == 7 || message.first < 0 && message.second == 88 { 1 } else { 0 }) { await reader.read(2, 3) }";
        const string secondScope = "using reader = openRelayReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string firstRead = "let firstResult = " + firstScope + "\nlet firstPage = firstResult?";
        const string secondRead = "let secondResult = " + secondScope + "\nlet secondPage = secondResult?";
        const string firstWriter = """
            (using writer = openWriter(1, if message.first == 8 { 1 } else { 0 }) {
                await writer.put(item, if message.first == 9 { 2 } else { 0 })
            })?
            """;
        static string Caller(string name, string first = firstRead, string second = secondRead,
            bool guard = false, string secondSource = "items", string trailing = "", string result = RelayInvoke) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{first}}
                let (firstItems, firstBlocked) = firstPage.values
                {{(guard ? "if firstBlocked { return Error(\"first batch declined\") } else { () }" : "")}}
                {{Batch(firstWriter, "firstItems")}}
                {{second}}
                let (items, secondBlocked) = secondPage.values
                {{(guard ? "if secondBlocked { return Error(\"second batch declined\") } else { () }" : "")}}
                {{Batch(Outside, secondSource)}}
                {{trailing}}
                {{result}}
            } }
            """;

        var module = Module + Relay + reader;
        var control = DSharpCompiler.Compile(module + Caller("InlineControl",
            "let firstPage = (" + firstScope + ")?", "let secondPage = (" + secondScope + ")?"), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0,
            $"Expected two inline batches before the ordinary relay: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("NamedCaller") + Caller("GuardedCaller", guard: true), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected two separately released named results before the ordinary relay: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", first: firstRead.Replace("let firstPage = firstResult?",
                "let alias = firstResult\nlet firstPage = alias?", StringComparison.Ordinal)),
            Caller("Bad", second: secondRead.Replace("let secondPage = secondResult?",
                "let alias = secondResult\nlet secondPage = alias?", StringComparison.Ordinal)),
            Caller("Bad", secondSource: "firstItems"),
            Caller("Bad").Replace("for item in items", "let alias = items\nfor item in alias", StringComparison.Ordinal),
            Caller("Bad", first: firstRead.Replace("reader.read(2, 3)", "reader.read((" + Invoke + ")?, 3)",
                StringComparison.Ordinal)),
            Caller("Bad", trailing: Batch(Outside)),
            Caller("Bad", result: "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            async Task RefuseBatch(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("relayBatchRefused", Result(pending), expected),
                    "a refused batch must prevent the later acquisition or Invoke");
            }
            await RefuseBatch(Request(first: -1, readOpen: 0, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(readOpen: -1, writerOpen: 0), "reader refused");
            await Refuse(handle, Request(first: 9, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 7, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 8, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -1, second: 88, readOpen: 0));
            await Reject<OverflowException>(handle, Request(readOpen: -1, readCleanup: 1, writerOpen: 0));
            if (name == names[1])
            {
                await RefuseBatch(Request(first: 4, readOpen: 0, writerOpen: 0), "first batch declined");
                await RefuseBatch(Request(readOpen: 2, writerOpen: 0), "second batch declined");
            }
            """;
        await AssertGeneratedExecution(compiled, path, ["NamedCaller", "GuardedCaller"], checks);
    }

    [Fact]
    public async Task DirectInvokePropagatesEachNamedReaderBeforeItsOwnWriterBatch()
    {
        const string path = "named-two-batch-direct.ds";
        const string reader = """

            type DirectPage { values: (List<int>, bool) }
            resource DirectReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<DirectPage, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(DirectPage { values = (items, seed == 42) })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openDirectReader(divisor: int, cleanup: int): DirectReader { DirectReader(84 / divisor, cleanup) }
            fn directBatchRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstScope = "using reader = openDirectReader(" +
            "if message.first < 0 { message.first } else { if message.first == 4 { 2 } else { 1 } }, " +
            "if message.first == 7 || message.first < 0 && message.second == 88 { 1 } else { 0 }) { await reader.read(2, 3) }";
        const string secondScope = "using reader = openDirectReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string firstRead = "let firstResult = " + firstScope + "\nlet firstPage = firstResult?";
        const string secondRead = "let secondResult = " + secondScope + "\nlet secondPage = secondResult?";
        const string firstWriter = """
            (using writer = openWriter(1, if message.first == 8 { 1 } else { 0 }) {
                await writer.put(item, if message.first == 9 { 2 } else { 0 })
            })?
            """;
        static string Caller(string name, string first = firstRead, string second = secondRead,
            bool guard = false, string secondSource = "items", string trailing = "") => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{first}}
                let (firstItems, firstBlocked) = firstPage.values
                {{(guard ? "if firstBlocked { return Error(\"first batch declined\") } else { () }" : "")}}
                {{Batch(firstWriter, "firstItems")}}
                {{second}}
                let (items, secondBlocked) = secondPage.values
                {{(guard ? "if secondBlocked { return Error(\"second batch declined\") } else { () }" : "")}}
                {{Batch(Outside, secondSource)}}
                {{trailing}}
                {{Invoke}}
            } }
            """;

        var module = Module + reader;
        const string inlineFirst = "let firstPage = (" + firstScope + ")?";
        const string inlineSecond = "let secondPage = (" + secondScope + ")?";
        var control = DSharpCompiler.Compile(module + Caller("InlineControl", inlineFirst, inlineSecond) +
            Caller("InlineGuardedControl", inlineFirst, inlineSecond, guard: true), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0,
            $"Expected two inline batches before direct Invoke: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("NamedCaller") + Caller("GuardedCaller", guard: true), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected two separately released named results before direct Invoke: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", first: firstRead.Replace("let firstPage = firstResult?",
                "let alias = firstResult\nlet firstPage = alias?", StringComparison.Ordinal)),
            Caller("Bad", second: secondRead.Replace("let secondPage = secondResult?",
                "let alias = secondResult\nlet secondPage = alias?", StringComparison.Ordinal)),
            Caller("Bad", secondSource: "firstItems"),
            Caller("Bad").Replace("for item in items", "let alias = items\nfor item in alias", StringComparison.Ordinal),
            Caller("Bad", first: firstRead.Replace("reader.read(2, 3)", "reader.read((" + Invoke + ")?, 3)",
                StringComparison.Ordinal)),
            Caller("Bad", trailing: Batch(Outside)),
            Caller("Bad").Replace("for item in firstItems", "for item in [message.first]", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            async Task RefuseBatch(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("directBatchRefused", Result(pending), expected),
                    "a refused batch must prevent the later acquisition or Invoke");
            }
            await RefuseBatch(Request(first: -1, readOpen: 0, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(readOpen: -1, writerOpen: 0), "reader refused");
            await Refuse(handle, Request(first: 9, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 7, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 8, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -1, second: 88, readOpen: 0));
            await Reject<OverflowException>(handle, Request(readOpen: -1, readCleanup: 1, writerOpen: 0));
            if (name == names[1])
            {
                await RefuseBatch(Request(first: 4, readOpen: 0, writerOpen: 0), "first batch declined");
                await RefuseBatch(Request(readOpen: 2, writerOpen: 0), "second batch declined");
            }
            """;
        await AssertGeneratedExecution(compiled, path, ["NamedCaller", "GuardedCaller"], checks);
    }

    [Fact]
    public async Task MixedReaderPropagationKeepsEachBatchOwnedBeforeInvoke()
    {
        const string path = "mixed-owned-batches.ds";
        const string reader = """

            type MixedPage { values: (List<int>, bool) }
            resource MixedReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<MixedPage, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(MixedPage { values = (items, seed == 42) })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openMixedReader(divisor: int, cleanup: int): MixedReader { MixedReader(84 / divisor, cleanup) }
            fn mixedBatchRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstScope = "using reader = openMixedReader(" +
            "if message.first < 0 { message.first } else { if message.first == 4 { 2 } else { 1 } }, " +
            "if message.first == 7 || message.first < 0 && message.second == 88 { 1 } else { 0 }) { await reader.read(2, 3) }";
        const string secondScope = "using reader = openMixedReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string firstInline = "let firstPage = (" + firstScope + ")?";
        const string secondInline = "let secondPage = (" + secondScope + ")?";
        const string firstNamed = "let firstResult = " + firstScope + "\nlet firstPage = firstResult?";
        const string secondNamed = "let secondResult = " + secondScope + "\nlet secondPage = secondResult?";
        const string firstWriter = """
            (using writer = openWriter(1, if message.first == 8 { 1 } else { 0 }) {
                await writer.put(item, if message.first == 9 { 2 } else { 0 })
            })?
            """;
        static string Caller(string name, string first, string second, string invoke = Invoke) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{first}}
                let (firstItems, firstBlocked) = firstPage.values
                if firstBlocked { return Error("first batch declined") } else { () }
                {{Batch(firstWriter, "firstItems")}}
                {{second}}
                let (items, secondBlocked) = secondPage.values
                if secondBlocked { return Error("second batch declined") } else { () }
                {{Batch(Outside)}}
                {{invoke}}
            } }
            """;

        var module = Module + Relay + reader;
        var compiled = DSharpCompiler.Compile(module +
            Caller("NamedFirstDirect", firstNamed, secondInline) + Caller("NamedSecondDirect", firstInline, secondNamed) +
            Caller("NamedFirstRelay", firstNamed, secondInline, RelayInvoke) +
            Caller("NamedSecondRelay", firstInline, secondNamed, RelayInvoke), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected either mixed order before both Invoke paths: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", firstNamed.Replace("let firstPage = firstResult?",
                "let alias = firstResult\nlet firstPage = alias?", StringComparison.Ordinal), secondInline),
            Caller("Bad", firstInline, secondNamed.Replace("let secondPage = secondResult?",
                "let alias = secondResult\nlet secondPage = alias?", StringComparison.Ordinal), RelayInvoke),
            Caller("Bad", firstInline, secondNamed, RelayInvoke)
                .Replace("for item in items", "for item in firstItems", StringComparison.Ordinal),
            Caller("Bad", firstNamed, secondInline)
                .Replace("for item in items", "let alias = items\nfor item in alias", StringComparison.Ordinal),
            Caller("Bad", firstNamed, "let secondPage = firstPage"),
            Caller("Bad", firstInline.Replace("reader.read(2, 3)", "reader.read((" + Invoke + ")?, 3)",
                StringComparison.Ordinal), secondNamed, RelayInvoke),
            Caller("Bad", firstNamed, secondInline, Batch(Outside) + "\n" + Invoke),
            Caller("Bad", firstInline, secondNamed, "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            async Task RefuseBatch(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("mixedBatchRefused", Result(pending), expected),
                    "a refused batch must prevent the later acquisition or Invoke");
            }
            await RefuseBatch(Request(first: -1, readOpen: 0, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(first: 4, readOpen: 0, writerOpen: 0), "first batch declined");
            await RefuseBatch(Request(readOpen: -1, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(readOpen: 2, writerOpen: 0), "second batch declined");
            await Refuse(handle, Request(first: 9, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 7, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 8, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -1, second: 88, readOpen: 0));
            await Reject<OverflowException>(handle, Request(readOpen: -1, readCleanup: 1, writerOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path,
            ["NamedFirstDirect", "NamedSecondDirect", "NamedFirstRelay", "NamedSecondRelay"], checks);
    }

    [Fact]
    public async Task RelayPreservesTheInlineReaderSourceAcrossPureReturnGuards()
    {
        const string path = "inline-relay-batch-guards.ds";
        const string reader = """

            type GuardPage { values: (List<int>, bool) }
            resource GuardReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<GuardPage, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(GuardPage { values = (items, seed == 42) })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openGuardReader(divisor: int, cleanup: int): GuardReader { GuardReader(84 / divisor, cleanup) }
            fn inlineGuardRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstRead = "let firstPage = (using reader = openGuardReader(" +
            "if message.first < 0 { message.first } else { if message.first == 4 { 2 } else { 1 } }, " +
            "if message.first == 7 || message.first < 0 && message.second == 88 { 1 } else { 0 }) { await reader.read(2, 3) })?";
        const string lastRead = "let page = (using reader = openGuardReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) })?";
        const string firstGuard = "if firstBlocked { return Error(\"first batch declined\") } else { () }";
        const string lastGuard = "if blocked { return Error(\"final batch declined\") } else { () }";
        const string firstWriter = """
            (using writer = openWriter(1, if message.first == 8 { 1 } else { 0 }) {
                await writer.put(item, if message.first == 9 { 2 } else { 0 })
            })?
            """;
        static string Caller(string name, bool guardFirst = true, bool guardLast = true, bool single = false,
            string first = firstRead, string source = "items", string invoke = RelayInvoke)
        {
            var initial = single ? "" : $$"""
                {{first}}
                let (firstItems, firstBlocked) = firstPage.values
                {{(guardFirst ? firstGuard : "")}}
                {{Batch(firstWriter, "firstItems")}}
                """;
            return $$"""

                actor {{name}} { Handle(message: Request): Result<int, string> {
                    {{initial}}
                    {{lastRead}}
                    let (items, blocked) = page.values
                    {{(guardLast ? lastGuard : "")}}
                    {{Batch(Outside, source)}}
                    {{invoke}}
                } }
                """;
        }

        var module = Module + Relay + reader;
        var controls = DSharpCompiler.Compile(module + Caller("UnguardedRelay", guardFirst: false, guardLast: false) +
            Caller("DerivedDirect", invoke: "await Invoke<Worker>(message with { first = if blocked { 1 } else { 2 } })"), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the unguarded relay and derived direct message controls: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("SingleCaller", single: true) +
            Caller("FirstGuardCaller", guardLast: false) + Caller("LastGuardCaller", guardFirst: false) + Caller("BothGuardsCaller"), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected each inline reader to keep its checked list through a pure guard: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", source: "firstItems"),
            Caller("Bad").Replace("for item in items", "let alias = items\nfor item in alias", StringComparison.Ordinal),
            Caller("Bad").Replace(lastGuard, lastGuard + "\n" + lastGuard, StringComparison.Ordinal),
            Caller("Bad").Replace("if blocked", "if identity(message.first) == 7", StringComparison.Ordinal),
            Caller("Bad", first: firstRead.Replace("reader.read(2, 3)", "reader.read((" + Invoke + ")?, 3)",
                StringComparison.Ordinal)),
            Caller("Bad", invoke: Batch(Outside) + "\n" + RelayInvoke),
            Caller("Bad", invoke: "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            async Task RefuseBatch(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("inlineGuardRefused", Result(pending), expected),
                    "a refused batch must prevent the later acquisition or Invoke");
            }
            await RefuseBatch(Request(readOpen: -1, writerOpen: 0), "reader refused");
            await Reject<OverflowException>(handle, Request(readOpen: 2, readCleanup: 1, writerOpen: 0));
            if (name != names[1])
                await RefuseBatch(Request(readOpen: 2, writerOpen: 0), "final batch declined");
            if (name != names[0])
            {
                await RefuseBatch(Request(first: -1, readOpen: 0, writerOpen: 0), "reader refused");
                await Refuse(handle, Request(first: 9, readOpen: 0, writerOpen: 0));
                await Reject<OverflowException>(handle, Request(first: 7, readOpen: 0, writerOpen: 0));
                await Reject<OverflowException>(handle, Request(first: 8, readOpen: 0, writerOpen: 0));
                await Reject<OverflowException>(handle, Request(first: -1, second: 88, readOpen: 0));
            }
            if (name == names[1] || name == names[3])
                await RefuseBatch(Request(first: 4, readOpen: 0, writerOpen: 0), "first batch declined");
            """;
        await AssertGeneratedExecution(compiled, path,
            ["SingleCaller", "FirstGuardCaller", "LastGuardCaller", "BothGuardsCaller"], checks);
    }

    [Fact]
    public async Task DirectInvokeUsesImmutableDataFromReleasedNamedReaderResults()
    {
        const string path = "named-reader-request-data.ds";
        const string reader = """

            type RequestBatch { values: (List<int>, bool) }
            resource RequestReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<RequestBatch, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(RequestBatch { values = (items, seed == 42) })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openRequestReader(divisor: int, cleanup: int): RequestReader { RequestReader(84 / divisor, cleanup) }
            fn namedReaderRefused(result: Result<int, string>): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == "reader refused"
                }
            }
            """;
        const string firstScope = "using reader = openRequestReader(" +
            "if message.first < 0 { message.first } else { if message.first == 4 { 2 } else { 1 } }, 0)" +
            " { await reader.read(2, 3) }";
        const string lastScope = "using reader = openRequestReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string firstInline = "let firstPage = (" + firstScope + ")?";
        const string lastInline = "let lastPage = (" + lastScope + ")?";
        const string firstNamed = "let firstOutcome = " + firstScope + "\nlet firstPage = firstOutcome?";
        const string lastNamed = "let lastOutcome = " + lastScope + "\nlet lastPage = lastOutcome?";
        const string lastValue = "(if lastBlocked { 10 } else { 20 })";
        const string derived = "await Invoke<Worker>(message with { first = if firstBlocked" +
            " { if lastBlocked { 110 } else { 120 } } else { if lastBlocked { 210 } else { 220 } } })";
        const string single = "await Invoke<Worker>(message with { first = " + lastValue + " })";
        static string Caller(string name, string first, string last, string invoke)
        {
            var preparation = first.Length == 0 ? string.Empty :
                first + "\nlet (firstItems, firstBlocked) = firstPage.values\n" +
                Batch("(using writer = openWriter(1, 0) { await writer.put(item, 0) })?", "firstItems");
            return $$"""

                actor {{name}} { Handle(message: Request): Result<int, string> {
                    {{preparation}}
                    {{last}}
                    let (items, lastBlocked) = lastPage.values
                    {{Batch(Outside)}}
                    {{invoke}}
                } }
                """;
        }

        var module = Module + Relay + reader;
        var compiled = DSharpCompiler.Compile(module +
            Caller("Control", firstNamed, lastNamed, Invoke) +
            Caller("SingleDerived", "", lastNamed, single) +
            Caller("NamedFirstDerived", firstNamed, lastInline, derived) +
            Caller("NamedLastDerived", firstInline, lastNamed, derived) +
            Caller("BothDerived", firstNamed, lastNamed, derived), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected proven reader values in direct Invoke requests: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", firstNamed, lastNamed.Replace("let lastPage = lastOutcome?",
                "let alias = lastOutcome\nlet lastPage = alias?", StringComparison.Ordinal), derived),
            Caller("Bad", firstNamed, lastNamed, "let alias = lastBlocked\n" +
                derived.Replace("lastBlocked", "alias", StringComparison.Ordinal)),
            Caller("Bad", firstNamed, lastNamed, derived)
                .Replace("for item in items", "for item in firstItems", StringComparison.Ordinal),
            Caller("Bad", firstNamed, lastNamed.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal), derived),
            Caller("Bad", firstNamed, lastNamed, "await Invoke<Worker>(message with { first = identity(" + lastValue + ") })"),
            Caller("Bad", firstNamed, lastNamed, derived.Replace("Invoke<Worker>(", "relay(2, ", StringComparison.Ordinal)),
            Caller("Bad", firstNamed, lastNamed, "await Invoke<Worker>(message with { first = " + lastValue + " + 1 })")
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string observer = """

            sealed class ReaderRequestObserver(object original, int first) : global::DSharp.Runtime.IActorDispatcher
            {
                public int Calls;
                public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
                public TaskCompletionSource<object> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

                public async Task<TResult> Invoke<TMessage, TResult>(global::DSharp.Runtime.ActorRoute<TMessage, TResult> route, TMessage message)
                {
                    Calls++;
                    var type = original.GetType();
                    if (route.Key != "Demo.Worker" || message.GetType() != type || ReferenceEquals(original, message))
                        throw new Exception("Invoke must forward a new request for the same nominal target");
                    foreach (var property in type.GetProperties())
                    {
                        var expected = property.Name == "first" ? first : property.GetValue(original);
                        if (!Equals(expected, property.GetValue(message)))
                            throw new Exception("unexpected derived request field " + property.Name);
                    }
                    Entered.SetResult();
                    return (TResult)await Reply.Task;
                }

                public Task<global::DSharp.Runtime.InvocationReceipt> Dispatch<TMessage, TResult>(global::DSharp.Runtime.ActorRoute<TMessage, TResult> route, TMessage message) =>
                    throw new Exception("unexpected Dispatch");
                public Task<global::DSharp.Runtime.PublicationReceipt> Publish<TMessage>(global::DSharp.Runtime.MessageContract<TMessage> contract, TMessage message) =>
                    throw new Exception("unexpected Publish");
            }
            """;
        const string checks = """
            async Task Check(MethodInfo caller, object request, int expected)
            {
                var recorder = new DSharp.Generated.ReaderRequestObserver(request, expected);
                var pending = (Task)caller.Invoke(null, [recorder, request])!;
                await recorder.Entered.Task.WaitAsync(Timeout);
                Require(recorder.Calls == 1 && !pending.IsCompleted, "the changed request must await one Invoke");
                var reply = Call("reply");
                recorder.Reply.SetResult(reply);
                await pending.WaitAsync(Timeout);
                Require(ReferenceEquals(Result(pending), reply), "the exact Invoke reply must be forwarded");
            }

            string[] derivedMethods = [DERIVED_METHODS];
            for (int i = 0; i < derivedMethods.Length; i++)
            {
                var caller = Find(derivedMethods[i]);
                await Check(caller, Request(), i == 0 ? 20 : 220);
                await Check(caller, Request(first: 4, readOpen: 2), i == 0 ? 10 : 110);
                if (i > 0)
                {
                    await Check(caller, Request(first: 4), 120);
                    await Check(caller, Request(readOpen: 2), 210);
                }

                var refused = Request(readOpen: -1, writerOpen: 0);
                var recorder = new DSharp.Generated.ReaderRequestObserver(refused, 0);
                var pending = (Task)caller.Invoke(null, [recorder, refused])!;
                await pending.WaitAsync(Timeout);
                Require(recorder.Calls == 0 && (bool)Call("namedReaderRefused", Result(pending)),
                    "a released reader refusal must bypass Invoke");

                var cleanup = Request(readOpen: -1, readCleanup: 1, writerOpen: 0);
                recorder = new DSharp.Generated.ReaderRequestObserver(cleanup, 0);
                pending = (Task)caller.Invoke(null, [recorder, cleanup])!;
                try { await pending.WaitAsync(Timeout); throw new Exception("expected reader cleanup fault"); }
                catch (OverflowException) { }
                Require(recorder.Calls == 0, "a cleanup fault must take precedence over the refusal and Invoke");
            }
            """;
        string[] names = ["SingleDerived", "NamedFirstDerived", "NamedLastDerived", "BothDerived"];
        var actors = names.Select(name => Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(actors, actor => Assert.True(actor.RequiresDispatcher));
        var methods = string.Join(", ", actors.Select(actor => $"\"{actor.ImplementationName}\""));
        await AssertGeneratedExecution(compiled with { CSharp = compiled.CSharp + observer },
            path, ["Control"], checks.Replace("DERIVED_METHODS", methods, StringComparison.Ordinal));
    }

    [Fact]
    public async Task LaterReaderCanUseImmutableDataFromTheReleasedFirstBatch()
    {
        const string path = "dependent-reader-batches.ds";
        const string reader = """

            type DependentPage { values: (List<int>, bool) }
            resource DependentReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<DependentPage, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(DependentPage { values = (items, seed == 42) })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openDependentReader(divisor: int, cleanup: int): DependentReader { DependentReader(84 / divisor, cleanup) }
            fn dependentReaderRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstScope = "using reader = openDependentReader(" +
            "if message.first < 0 { message.first } else { if message.first == 4 { 2 } else { 1 } }, " +
            "if message.first == 7 || message.first < 0 && message.second == 88 { 1 } else { 0 }) { await reader.read(2, 3) }";
        const string selector = "if firstSelected { 2 } else { message.readOpen }";
        const string secondScope = "using reader = openDependentReader(" + selector + ", message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string firstNamed = "let firstOutcome = " + firstScope + "\nlet firstPage = firstOutcome?";
        const string secondNamed = "let secondOutcome = " + secondScope + "\nlet secondPage = secondOutcome?";
        const string firstInline = "let firstPage = (" + firstScope + ")?";
        const string secondInline = "let secondPage = (" + secondScope + ")?";
        const string secondGuard = "if selected { return Error(\"second acquisition selected\") } else { () }";
        const string firstWriter = """
            (using writer = openWriter(1, if message.first == 8 { 1 } else { 0 }) {
                await writer.put(item, if message.first == 9 { 2 } else { 0 })
            })?
            """;
        static string Caller(string name, string first = firstNamed, string second = secondNamed, bool guard = true,
            string source = "items", string invoke = Invoke) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{first}}
                let (firstItems, firstSelected) = firstPage.values
                {{Batch(firstWriter, "firstItems")}}
                {{second}}
                let (items, selected) = secondPage.values
                {{(guard ? secondGuard : "")}}
                {{Batch(Outside, source)}}
                {{invoke}}
            } }
            """;

        var module = Module + Relay + reader;
        var controls = DSharpCompiler.Compile(module + Caller("InlineDirect", firstInline, secondInline, guard: false) +
            Caller("InlineRelay", firstInline, secondInline, guard: false, invoke: RelayInvoke), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the existing inline controls: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("NamedDirect") + Caller("NamedRelay", invoke: RelayInvoke) +
            Caller("MixedDirect", first: firstInline) + Caller("MixedRelay", second: secondInline, invoke: RelayInvoke), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected the second acquisition to use the first reader's released data: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", first: firstNamed.Replace("let firstPage = firstOutcome?",
                "let alias = firstOutcome\nlet firstPage = alias?", StringComparison.Ordinal)),
            Caller("Bad", source: "firstItems"),
            Caller("Bad").Replace("for item in items", "let alias = items\nfor item in alias", StringComparison.Ordinal),
            Caller("Bad", second: secondNamed.Replace(selector, "identity(" + selector + ")", StringComparison.Ordinal)),
            Caller("Bad", second: secondNamed.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Caller("Bad", invoke: Batch(Outside) + "\n" + Invoke),
            Caller("Bad", invoke: "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            async Task RefuseBatch(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("dependentReaderRefused", Result(pending), expected),
                    "the released result must retain its typed outcome and skip Invoke");
            }
            await RefuseBatch(Request(first: 4, readOpen: 0, writerOpen: 0), "second acquisition selected");
            await RefuseBatch(Request(first: -1, readOpen: 0, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(readOpen: -1, writerOpen: 0), "reader refused");
            await Refuse(handle, Request(first: 9, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 4, readOpen: 0, readCleanup: 1, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 7, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 8, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -1, second: 88, readOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["NamedDirect", "NamedRelay", "MixedDirect", "MixedRelay"], checks);
    }

    [Fact]
    public async Task HelperUsesReleasedNamedReaderDataToSelectTheSecondBatch()
    {
        const string path = "dependent-helper-batches.ds";
        const string reader = """

            type HelperPage { values: (List<int>, bool) }
            resource HelperReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<HelperPage, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(HelperPage { values = (items, seed == 42) })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openHelperReader(divisor: int, cleanup: int): HelperReader { HelperReader(84 / divisor, cleanup) }
            fn helperBatchRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstScope = "using reader = openHelperReader(" +
            "if message.first < 0 { message.first } else { if message.first == 4 { 2 } else { 1 } }, " +
            "if message.first == 7 || message.first < 0 && message.second == 88 { 1 } else { 0 }) { await reader.read(2, 3) }";
        const string selector = "if selectSecond { 2 } else { message.readOpen }";
        const string secondScope = "using reader = openHelperReader(" + selector + ", message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string firstNamed = "let firstOutcome = " + firstScope + "\nlet firstPage = firstOutcome?";
        const string firstInline = "let firstPage = (" + firstScope + ")?";
        const string secondNamed = "let secondOutcome = " + secondScope + "\nlet secondPage = secondOutcome?";
        const string secondInline = "let secondPage = (" + secondScope + ")?";
        const string firstWriter = """
            (using writer = openWriter(1, if message.first == 8 { 1 } else { 0 }) {
                await writer.put(item, if message.first == 9 { 2 } else { 0 })
            })?
            """;
        static string Caller(string name, string first = firstNamed, string second = secondNamed,
            bool optional = false, string source = "items", string invoke = Invoke)
        {
            var secondBatch = second + "\nlet (items, blocked) = secondPage.values\n" +
                "if blocked { return Error(\"second acquisition selected\") } else { () }\n" + Batch(Outside, source);
            return $$"""

                actor {{name}} {
                    async finish(marker: int, message: Request): Result<int, string> {
                        {{first}}
                        let (firstItems, selectSecond) = firstPage.values
                        {{Batch(firstWriter, "firstItems")}}
                        {{(optional ? "if selectSecond { () } else {\n" + secondBatch + "\n}" : secondBatch)}}
                        {{invoke}}
                    }
                    Handle(message: Request): Result<int, string> { await finish(2, message) }
                }
                """;
        }

        var module = Module + reader;
        var control = DSharpCompiler.Compile(module + Caller("InlineControl", firstInline) +
            Caller("InlineOptionalControl", firstInline, optional: true), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0,
            $"Expected both inline-first helper controls: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("NamedRequired") +
            Caller("InlineSecondRequired", second: secondInline) + Caller("NamedOptional", optional: true) +
            Caller("InlineSecondOptional", second: secondInline, optional: true), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected the first named reader to select a checked second helper batch: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", first: firstNamed.Replace("let firstPage = firstOutcome?",
                "let alias = firstOutcome\nlet firstPage = alias?", StringComparison.Ordinal)),
            Caller("Bad", source: "firstItems"),
            Caller("Bad", optional: true).Replace("for item in items", "let alias = items\nfor item in alias", StringComparison.Ordinal),
            Caller("Bad", second: secondNamed.Replace(selector, "identity(" + selector + ")", StringComparison.Ordinal)),
            Caller("Bad", second: secondNamed.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,",
                StringComparison.Ordinal)),
            Caller("Bad", invoke: Batch(Outside) + "\n" + Invoke),
            Caller("Bad", invoke: "await Invoke<Worker>(message with { first = 2 })"),
            Caller("Bad").Replace("await finish(2, message)", "await finish(identity(2), message)", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            async Task RefuseBatch(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("helperBatchRefused", Result(pending), expected),
                    "a released batch must return its refusal before later work or Invoke");
            }
            if (name == names[2] || name == names[3])
                await Accept(handle, Request(first: 4, readOpen: 0, readCleanup: 1, writerOpen: 0));
            else
            {
                await RefuseBatch(Request(first: 4, readOpen: 0, writerOpen: 0), "second acquisition selected");
                await Reject<OverflowException>(handle, Request(first: 4, readOpen: 0, readCleanup: 1, writerOpen: 0));
            }
            await RefuseBatch(Request(first: -1, readOpen: 0, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(readOpen: -1, writerOpen: 0), "reader refused");
            await Refuse(handle, Request(first: 9, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 7, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 8, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -1, second: 88, readOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path,
            ["NamedRequired", "InlineSecondRequired", "NamedOptional", "InlineSecondOptional"], checks);
    }

    [Fact]
    public async Task RelayCanSkipOrCompleteTheSecondReaderBatch()
    {
        const string path = "optional-reader-relay.ds";
        const string reader = """

            type OptionalRelayPage { values: (List<int>, bool) }
            resource OptionalRelayReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<OptionalRelayPage, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(OptionalRelayPage { values = (items, seed == 42) })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openOptionalRelayReader(divisor: int, cleanup: int): OptionalRelayReader { OptionalRelayReader(84 / divisor, cleanup) }
            fn optionalRelayRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstScope = "using reader = openOptionalRelayReader(" +
            "if message.first < 0 { message.first } else { if message.first == 4 { 2 } else { 1 } }, " +
            "if message.first == 7 || message.first < 0 && message.second == 88 { 1 } else { 0 }) { await reader.read(2, 3) }";
        const string secondScope = "using reader = openOptionalRelayReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string firstNamed = "let firstOutcome = " + firstScope + "\nlet firstPage = firstOutcome?";
        const string firstInline = "let firstPage = (" + firstScope + ")?";
        const string secondNamed = "let secondOutcome = " + secondScope + "\nlet secondPage = secondOutcome?";
        const string secondInline = "let secondPage = (" + secondScope + ")?";
        const string firstWriter = """
            (using writer = openWriter(1, if message.first == 8 { 1 } else { 0 }) {
                await writer.put(item, if message.first == 9 { 2 } else { 0 })
            })?
            """;
        static string Caller(string name, string first = firstNamed, string second = secondNamed,
            bool optional = true, bool reversed = false, string selector = "selectSecond", string skip = "()",
            string source = "items", string invoke = RelayInvoke)
        {
            var secondBatch = second + "\nlet (items, blocked) = secondPage.values\n" +
                "if blocked { return Error(\"second batch declined\") } else { () }\n" + Batch(Outside, source);
            var continuation = secondBatch;
            if (optional)
                continuation = reversed
                    ? "if !" + selector + " {\n" + secondBatch + "\n} else { " + skip + " }"
                    : "if " + selector + " { " + skip + " } else {\n" + secondBatch + "\n}";
            return $$"""

                actor {{name}} { Handle(message: Request): Result<int, string> {
                    {{first}}
                    let (firstItems, selectSecond) = firstPage.values
                    {{Batch(firstWriter, "firstItems")}}
                    {{continuation}}
                    {{invoke}}
                } }
                """;
        }

        var module = Module + Relay + reader;
        var control = DSharpCompiler.Compile(module + Caller("RequiredControl", optional: false), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0,
            $"Expected the required second-batch relay control: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("NamedRelay") + Caller("ReversedRelay", reversed: true) +
            Caller("MixedRelay", second: secondInline) + Caller("InlineRelay", firstInline, secondInline), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected either pure selection arm to finish its own second reader batch: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", first: firstNamed.Replace("let firstPage = firstOutcome?",
                "let alias = firstOutcome\nlet firstPage = alias?", StringComparison.Ordinal)),
            Caller("Bad", source: "firstItems"),
            Caller("Bad").Replace("for item in items", "let alias = items\nfor item in alias", StringComparison.Ordinal),
            Caller("Bad", selector: "identity(message.first) == 4"),
            Caller("Bad", second: secondNamed.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Caller("Bad", skip: "using writer = openWriter(1, 0) { (await writer.put(2, 0))? }"),
            Caller("Bad", invoke: Batch(Outside, "firstItems") + "\n" + RelayInvoke),
            Caller("Bad", invoke: "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            async Task RefuseBatch(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("optionalRelayRefused", Result(pending), expected),
                    "a released batch refusal must prevent subsequent work and Invoke");
            }
            await Accept(handle, Request(first: 4, readOpen: 0, readCleanup: 1, writerOpen: 0));
            await RefuseBatch(Request(first: -1, readOpen: 0, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(readOpen: -1, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(readOpen: 2, writerOpen: 0), "second batch declined");
            await Refuse(handle, Request(first: 9, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(readOpen: 2, readCleanup: 1, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 7, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 8, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -1, second: 88, readOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["NamedRelay", "ReversedRelay", "MixedRelay", "InlineRelay"], checks);
    }

    [Fact]
    public async Task DirectInvokeCanSkipOrCompleteTheSecondReaderBatch()
    {
        const string path = "optional-reader-direct.ds";
        const string reader = """

            type OptionalDirectPage { values: (List<int>, bool) }
            resource OptionalDirectReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<OptionalDirectPage, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(OptionalDirectPage { values = (items, seed == 42) })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openOptionalDirectReader(divisor: int, cleanup: int): OptionalDirectReader { OptionalDirectReader(84 / divisor, cleanup) }
            fn optionalDirectRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstScope = "using reader = openOptionalDirectReader(" +
            "if message.first < 0 { message.first } else { if message.first == 4 { 2 } else { 1 } }, " +
            "if message.first == 7 || message.first < 0 && message.second == 88 { 1 } else { 0 }) { await reader.read(2, 3) }";
        const string secondScope = "using reader = openOptionalDirectReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string firstNamed = "let firstOutcome = " + firstScope + "\nlet firstPage = firstOutcome?";
        const string firstInline = "let firstPage = (" + firstScope + ")?";
        const string secondNamed = "let secondOutcome = " + secondScope + "\nlet secondPage = secondOutcome?";
        const string secondInline = "let secondPage = (" + secondScope + ")?";
        const string firstWriter = """
            (using writer = openWriter(1, if message.first == 8 { 1 } else { 0 }) {
                await writer.put(item, if message.first == 9 { 2 } else { 0 })
            })?
            """;
        static string Caller(string name, string first = firstNamed, string second = secondNamed,
            bool reversed = false, string source = "items", string selector = "firstBlocked",
            string skip = "()", string invoke = Invoke)
        {
            var active = second + "\nlet (items, blocked) = secondPage.values\n" +
                "if blocked { return Error(\"second batch declined\") } else { () }\n" + Batch(Outside, source);
            var selection = reversed ? "if !" + selector + " {\n" + active + "\n} else { " + skip + " }" :
                "if " + selector + " { " + skip + " } else {\n" + active + "\n}";
            return $$"""

                actor {{name}} { Handle(message: Request): Result<int, string> {
                    {{first}}
                    let (firstItems, firstBlocked) = firstPage.values
                    {{Batch(firstWriter, "firstItems")}}
                    {{selection}}
                    {{invoke}}
                } }
                """;
        }

        var module = Module + reader;
        var compiled = DSharpCompiler.Compile(module + Caller("NamedDirect") + Caller("ReversedDirect", reversed: true) +
            Caller("MixedDirect", second: secondInline) + Caller("InlineDirect", firstInline, secondInline) +
            Caller("DerivedDirect", invoke: "await Invoke<Worker>(message with { first = if firstBlocked { 71 } else { 93 } })"), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected a checked optional second reader batch before direct Invoke: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", first: firstNamed.Replace("let firstPage = firstOutcome?",
                "let alias = firstOutcome\nlet firstPage = alias?", StringComparison.Ordinal)),
            Caller("Bad", source: "firstItems"),
            Caller("Bad").Replace("for item in items", "let alias = items\nfor item in alias", StringComparison.Ordinal),
            Caller("Bad", selector: "identity(message.first) == 4"),
            Caller("Bad", second: secondNamed.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,",
                StringComparison.Ordinal)),
            Caller("Bad", skip: "using writer = openWriter(1, 0) { (await writer.put(2, 0))? }"),
            Caller("Bad", invoke: Batch(Outside, "firstItems") + "\n" + Invoke),
            Caller("Bad", invoke: "await Invoke<Worker>(message with { first = identity(2) })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        var outsideArm = DSharpCompiler.Compile(module + Caller("BadScope",
            invoke: "await Invoke<Worker>(message with { first = if blocked { 71 } else { 93 } })"), path);
        Assert.True(outsideArm.CSharp is null && outsideArm.Diagnostics.Any(diagnostic =>
            diagnostic.Code == "DS2007" && diagnostic.Path == path),
            $"Expected the optional reader's binding to stay in its arm: {string.Join("; ", outsideArm.Diagnostics)}");

        const string checks = """
            async Task RefuseBatch(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("optionalDirectRefused", Result(pending), expected),
                    "a released reader refusal must prevent later work and Invoke");
            }
            await Accept(handle, Request(first: 4, readOpen: 0, readCleanup: 1, writerOpen: 0));
            await RefuseBatch(Request(first: -1, readOpen: 0, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(readOpen: -1, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(readOpen: 2, writerOpen: 0), "second batch declined");
            await Refuse(handle, Request(first: 9, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(readOpen: 2, readCleanup: 1, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 7, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 8, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -1, second: 88, readOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["NamedDirect", "ReversedDirect", "MixedDirect", "InlineDirect"], checks);
    }

    [Fact]
    public async Task ARequiredBatchFollowsAnOptionalFirstReaderBeforeInvoke()
    {
        const string path = "optional-first-reader.ds";
        const string reader = """

            resource OptionalFirstReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<List<int>, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(items)
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openOptionalFirstReader(divisor: int, cleanup: int): OptionalFirstReader { OptionalFirstReader(84 / divisor, cleanup) }
            fn batchRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstRead = "using reader = openOptionalFirstReader(" +
            "if message.first == 4 { 0 } else { if message.first < 0 { message.first } else { 1 } }, " +
            "if message.first == 7 || message.first < 0 && message.second == 88 { 1 } else { 0 }) { await reader.read(2, 3) }";
        const string requiredRead = "using reader = openOptionalFirstReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string optionalNamed = "let firstOutcome = " + firstRead + "\nlet firstItems = firstOutcome?";
        const string optionalInline = "let firstItems = (" + firstRead + ")?";
        const string requiredNamed = "let requiredOutcome = " + requiredRead + "\nlet items = requiredOutcome?";
        const string requiredInline = "let items = (" + requiredRead + ")?";
        const string firstWriter = """
            (using writer = openWriter(1, if message.first == 8 { 1 } else { 0 }) {
                await writer.put(item, if message.first == 9 { 2 } else { 0 })
            })?
            """;

        static string FirstBatch(string binding) => binding + "\n" + Batch(firstWriter, "firstItems");
        static string Select(string batch, bool reversed = false, string skip = "()") => reversed
            ? "if message.first != 4 {\n" + batch + "\n} else { " + skip + " }"
            : "if message.first == 4 { " + skip + " } else {\n" + batch + "\n}";
        static string Caller(string name, string first, string required, string invoke = Invoke) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{first}}
                {{required}}
                {{invoke}}
            } }
            """;

        const string requiredGuard = "\nif message.readOpen == 2 { return Error(\"second batch declined\") } else { () }\n";
        var writers = Batch(Outside);
        var required = requiredNamed + requiredGuard + writers;
        var inline = requiredInline + requiredGuard + writers;
        var first = FirstBatch(optionalNamed);
        var optional = Select(first);
        var reversed = Select(FirstBatch(optionalInline), reversed: true);
        var module = Module + Relay + reader;
        var control = DSharpCompiler.Compile(module + Caller("DirectControl", first, required) +
            Caller("RelayControl", first, required, RelayInvoke), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0,
            $"Expected both required-first controls: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("NamedDirect", optional, required) +
            Caller("InlineDirect", reversed, inline) + Caller("NamedRelay", optional, required, RelayInvoke) +
            Caller("InlineRelay", reversed, inline, RelayInvoke), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected an optional first batch before a separately required reader: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", optional, ""),
            Caller("Bad", optional, Select(required, reversed: true), RelayInvoke),
            Caller("Bad", optional, requiredNamed),
            Caller("Bad", Select(first.Replace("let firstItems = firstOutcome?",
                "let alias = firstOutcome\nlet firstItems = alias?", StringComparison.Ordinal)), required),
            Caller("Bad", optional, required.Replace("let items = requiredOutcome?",
                "let alias = requiredOutcome\nlet items = alias?", StringComparison.Ordinal)),
            Caller("Bad", optional, required.Replace("in items", "in [2, 3]", StringComparison.Ordinal), RelayInvoke),
            Caller("Bad", optional.Replace("message.first == 4", "identity(message.first) == 4", StringComparison.Ordinal), required),
            Caller("Bad", Select(first, skip: "using writer = openWriter(1, 0) { (await writer.put(2, 0))? }"), required),
            Caller("Bad", optional, required.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Caller("Bad", optional, required, "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        var outsideArm = DSharpCompiler.Compile(module + Caller("BadScope", optional,
            required.Replace("in items", "in firstItems", StringComparison.Ordinal)), path);
        Assert.True(outsideArm.CSharp is null && outsideArm.Diagnostics.Any(diagnostic =>
            diagnostic.Code == "DS2007" && diagnostic.Path == path),
            $"Expected the optional reader's binding to stay in its arm: {string.Join("; ", outsideArm.Diagnostics)}");

        const string checks = """
            async Task RefuseBatch(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("batchRefused", Result(pending), expected),
                    "a released reader refusal must prevent Invoke");
            }
            await Accept(handle, Request(first: 4));
            await RefuseBatch(Request(first: 4, readOpen: -1, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(first: -1, readOpen: 0, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(first: 4, readOpen: 2, writerOpen: 0), "second batch declined");
            await Refuse(handle, Request(first: 9, readOpen: 0, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 4, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 4, readCleanup: 1, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 7, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 8, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -1, second: 88, readOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["NamedDirect", "InlineDirect", "NamedRelay", "InlineRelay"], checks);
    }

    [Fact]
    public async Task HelperCanSkipFirstBatchBeforeRequiredNamedReader()
    {
        const string path = "optional-first-helper.ds";
        const string reader = """

            type HelperRequiredPage { values: (List<int>, bool) }
            resource HelperRequiredReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<HelperRequiredPage, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(HelperRequiredPage { values = (items, seed == 42) })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openHelperRequiredReader(divisor: int, cleanup: int): HelperRequiredReader { HelperRequiredReader(84 / divisor, cleanup) }
            fn helperRequiredRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstScope = "using reader = openHelperRequiredReader(" +
            "if message.first == 4 { 0 } else { if message.first < 0 { message.first } else { 1 } }, " +
            "if message.first == 7 || message.first < 0 && message.second == 88 { 1 } else { 0 }) { await reader.read(2, 3) }";
        const string requiredScope = "using reader = openHelperRequiredReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string firstNamed = "let firstOutcome = " + firstScope + "\nlet firstPage = firstOutcome?";
        const string firstInline = "let firstPage = (" + firstScope + ")?";
        const string requiredNamed = "let requiredOutcome = " + requiredScope + "\nlet requiredPage = requiredOutcome?";
        const string requiredInline = "let requiredPage = (" + requiredScope + ")?";
        const string firstWriter = """
            (using writer = openWriter(1, if message.first == 8 { 1 } else { 0 }) {
                await writer.put(item, if message.first == 9 { 2 } else { 0 })
            })?
            """;

        static string Select(string active, bool reversed = false) =>
            reversed ? "if !(message.first == 4) {\n" + active + "\n} else { () }" :
                "if message.first == 4 { () } else {\n" + active + "\n}";
        static string First(string read) =>
            read + "\nlet (firstItems, firstBlocked) = firstPage.values\n" + Batch(firstWriter, "firstItems");
        static string Required(string read, string source = "items") =>
            read + "\nlet (items, blocked) = requiredPage.values\n" +
            "if blocked { return Error(\"required batch declined\") } else { () }\n" + Batch(Outside, source);
        static string Caller(string name, string first, string required, string invoke = Invoke) => $$"""

            actor {{name}} {
                async finish(marker: int, message: Request): Result<int, string> {
                    {{first}}
                    {{required}}
                    {{invoke}}
                }
                Handle(message: Request): Result<int, string> { await finish(2, message) }
            }
            """;

        var module = Module + reader;
        var optional = Select(First(firstNamed));
        var required = Required(requiredNamed);
        var controls = DSharpCompiler.Compile(module + Caller("InlineRequired", optional, Required(requiredInline)), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the existing required inline reader control: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("NamedHelper", optional, required) +
            Caller("ReversedNamedHelper", Select(First(firstNamed), reversed: true), required) +
            Caller("InlineHelper", Select(First(firstInline)), required) +
            Caller("ReversedInlineHelper", Select(First(firstInline), reversed: true), required), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected a required named reader after either optional helper arm: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", optional, ""),
            Caller("Bad", optional, Select(required, reversed: true)),
            Caller("Bad", Select(First(firstNamed.Replace("let firstPage = firstOutcome?",
                "let alias = firstOutcome\nlet firstPage = alias?", StringComparison.Ordinal))), required),
            Caller("Bad", optional, Required(requiredNamed.Replace("let requiredPage = requiredOutcome?",
                "let alias = requiredOutcome\nlet requiredPage = alias?", StringComparison.Ordinal))),
            Caller("Bad", optional, Required(requiredNamed, "[2, 3]")),
            Caller("Bad", optional.Replace("message.first == 4", "identity(message.first) == 4", StringComparison.Ordinal), required),
            Caller("Bad", optional, Required(requiredNamed.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal))),
            Caller("Bad", optional, required, "await Invoke<Worker>(message with { first = 2 })"),
            Caller("Bad", optional, required).Replace("await finish(2, message)",
                "await finish(identity(2), message)", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);
        var outsideArm = DSharpCompiler.Compile(module + Caller("BadScope", optional,
            Required(requiredNamed, "firstItems")), path);
        Assert.True(outsideArm.CSharp is null && outsideArm.Diagnostics.Any(diagnostic =>
            diagnostic.Code == "DS2007" && diagnostic.Path == path),
            $"Expected the optional reader's bindings to stay in its arm: {string.Join("; ", outsideArm.Diagnostics)}");

        const string checks = """
            async Task RefuseBatch(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("helperRequiredRefused", Result(pending), expected),
                    "a released reader refusal must prevent later work and Invoke");
            }
            await Accept(handle, Request(first: 4));
            await RefuseBatch(Request(first: 4, readOpen: -1, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(first: 4, readOpen: 2, writerOpen: 0), "required batch declined");
            await RefuseBatch(Request(first: -1, readOpen: 0, writerOpen: 0), "reader refused");
            await Refuse(handle, Request(first: 9, readOpen: 0, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 4, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 4, readOpen: -1, readCleanup: 1, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 7, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 8, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -1, second: 88, readOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path,
            ["NamedHelper", "ReversedNamedHelper", "InlineHelper", "ReversedInlineHelper"], checks);
    }

    [Fact]
    public async Task AReleasedOptionalFirstBatchMayReturnBeforeTheRequiredReader()
    {
        const string path = "optional-first-guard.ds";
        const string reader = """

            resource GuardReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<List<int>, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(items)
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openGuardReader(divisor: int, cleanup: int): GuardReader { GuardReader(84 / divisor, cleanup) }
            fn guardRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstRead = "using reader = openGuardReader(" +
            "if message.first == 4 { 0 } else { if message.first < 0 { message.first } else { 1 } }, " +
            "if message.first == 7 || message.first < 0 && message.decline == 65 { 1 } else { 0 }) { await reader.read(2, 3) }";
        const string requiredRead = "using reader = openGuardReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string optionalNamed = "let firstOutcome = " + firstRead + "\nlet firstItems = firstOutcome?";
        const string optionalInline = "let firstItems = (" + firstRead + ")?";
        const string requiredNamed = "let requiredOutcome = " + requiredRead + "\nlet items = requiredOutcome?";
        const string requiredInline = "let items = (" + requiredRead + ")?";
        const string firstWriter = """
            (using writer = openWriter(1, if message.first == 8 { 1 } else { 0 }) {
                await writer.put(item, if message.first == 9 { 2 } else { 0 })
            })?
            """;
        const string guard = "if message.second == 88 { return Error(\"batch declined\") } else { () }";
        const string reversedGuard = "if message.second != 88 { () } else { return Error(\"batch declined\") }";

        static string FirstBatch(string binding) => binding + "\n" + Batch(firstWriter, "firstItems");
        static string Select(string batch, bool reversed = false) => reversed
            ? "if message.first != 4 {\n" + batch + "\n} else { () }"
            : "if message.first == 4 { () } else {\n" + batch + "\n}";
        static string Caller(string name, string first, string required, string gate = guard, string invoke = Invoke) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{first}}
                {{gate}}
                {{required}}
                {{invoke}}
            } }
            """;

        var writers = Batch(Outside);
        var required = requiredNamed + "\n" + writers;
        var inline = requiredInline + "\n" + writers;
        var first = FirstBatch(optionalNamed);
        var optional = Select(first);
        var reversed = Select(FirstBatch(optionalInline), reversed: true);
        var module = Module + Relay + reader;
        var control = DSharpCompiler.Compile(module + Caller("DirectControl", optional, required, gate: "") +
            Caller("RelayControl", reversed, inline, gate: "", invoke: RelayInvoke), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0,
            $"Expected the checked optional-first controls: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("NamedDirect", optional, required) +
            Caller("InlineDirect", reversed, inline, reversedGuard) +
            Caller("NamedRelay", optional, required, invoke: RelayInvoke) +
            Caller("InlineRelay", reversed, inline, reversedGuard, RelayInvoke), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected the return guard after optional first work: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", optional, required, guard.Replace("message.second", "identity(message.second)", StringComparison.Ordinal)),
            Caller("Bad", optional, required, guard.Replace("Error(\"batch declined\")", Invoke, StringComparison.Ordinal)),
            Caller("Bad", optional, required, guard.Replace("else { () }", "else { let extra = message.first\n() }", StringComparison.Ordinal)),
            Caller("Bad", optional, requiredNamed),
            Caller("Bad", optional, Select(required, reversed: true), invoke: RelayInvoke),
            Caller("Bad", Select(first.Replace("let firstItems = firstOutcome?",
                "let alias = firstOutcome\nlet firstItems = alias?", StringComparison.Ordinal)), required),
            Caller("Bad", optional, required.Replace("let items = requiredOutcome?",
                "let alias = requiredOutcome\nlet items = alias?", StringComparison.Ordinal)),
            Caller("Bad", optional, required.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Caller("Bad", optional, required, invoke: "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        var outsideArm = DSharpCompiler.Compile(module + Caller("BadScope", optional, required,
            guard.Replace("message.second == 88", "firstItems == firstItems", StringComparison.Ordinal)), path);
        Assert.True(outsideArm.CSharp is null && outsideArm.Diagnostics.Any(diagnostic =>
            diagnostic.Code == "DS2007" && diagnostic.Path == path),
            $"Expected the optional first reader bindings to stay in their arm: {string.Join("; ", outsideArm.Diagnostics)}");

        const string checks = """
            async Task RefuseBatch(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("guardRefused", Result(pending), expected),
                    "the typed guard or first reader refusal must prevent Invoke");
            }
            await Accept(handle, Request(first: 4));
            await RefuseBatch(Request(first: 4, second: 88, readOpen: 0, writerOpen: 0), "batch declined");
            await RefuseBatch(Request(second: 88, readOpen: 0, writerOpen: 0), "batch declined");
            await RefuseBatch(Request(first: -1, second: 88, readOpen: 0, writerOpen: 0), "reader refused");
            await Refuse(handle, Request(first: 9, second: 88, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 7, second: 88, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 8, second: 88, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -2, second: 88, decline: 65, readOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 4, readOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["NamedDirect", "InlineDirect", "NamedRelay", "InlineRelay"], checks);
    }

    [Fact]
    public async Task ReleasedRequiredBatchesMayReturnBetweenOwnedStages()
    {
        const string path = "inter-batch-guard.ds";
        const string readers = """

            type FirstPage { values: (List<int>, bool) }
            resource OrderedReader(seed: int, cleanup: int) {
                async first(value: int): Result<FirstPage, string> {
                    if seed < 0 { Error("first reader refused") }
                    else { Success(FirstPage { values = ([await later(2), 3], value == 77) }) }
                }
                async second(first: int, second: int): Result<List<int>, string> {
                    let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                    Success(items)
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openOrderedReader(divisor: int, cleanup: int): OrderedReader { OrderedReader(84 / divisor, cleanup) }
            fn refusedBetweenBatches(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstRead = "let firstOutcome = using reader = openOrderedReader(" +
            "if message.first == 74 { 0 } else { if message.first < 0 { message.first } else { 1 } }, " +
            "if message.first == 77 && message.decline == 8 { 1 } else { 0 }) { await reader.first(message.first) }";
        const string first = firstRead + "\n" + """
            let firstPage = firstOutcome?
            let (firstItems, firstBlocked) = firstPage.values
            for item in firstItems {
                (using writer = openWriter(1, if message.first == 77 && message.decline == 9 { 1 } else { 0 }) {
                    await writer.put(item, if message.first == 77 && message.decline == 10 { 2 } else { 0 })
                })?
            }
            """;
        const string secondRead = "using reader = openOrderedReader(message.readOpen, message.readCleanup)" +
            " { await reader.second(message.first, message.second) }";
        const string named = "let secondOutcome = " + secondRead + "\nlet items = secondOutcome?";
        const string inline = "let items = (" + secondRead + ")?";
        const string guard = "if firstBlocked { return Error(\"between batches declined\") } else { () }";
        const string reversed = "if !firstBlocked { () } else { return Error(\"between batches declined\") }";

        static string Caller(string name, string next, string gate = guard, string invoke = Invoke,
            string firstBatch = first, string writerBatch = "for item in items { " + Outside + " }") => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{firstBatch}}
                {{gate}}
                {{next}}
                {{writerBatch}}
                {{invoke}}
            } }
            """;

        var module = Module + Relay + readers;
        var controls = DSharpCompiler.Compile(module +
            Caller("NamedDirectControl", named, gate: "") +
            Caller("InlineDirectControl", inline, gate: "") +
            Caller("NamedRelayControl", named, gate: "", invoke: RelayInvoke) +
            Caller("InlineRelayControl", inline, gate: "", invoke: RelayInvoke), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected both required batches without the inter-batch guard: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(module +
            Caller("NamedDirect", named) + Caller("InlineDirect", inline, reversed) +
            Caller("NamedRelay", named, invoke: RelayInvoke) + Caller("InlineRelay", inline, reversed, RelayInvoke), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected a checked typed return between the two required batches: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", named, guard.Replace("firstBlocked", "identity(message.first) == 77", StringComparison.Ordinal)),
            Caller("Bad", named, guard + "\n" + guard),
            Caller("Bad", inline, guard.Replace("Error(\"between batches declined\")", Invoke, StringComparison.Ordinal)),
            Caller("Bad", named, firstBatch: first.Replace("let firstPage = firstOutcome?",
                "let alias = firstOutcome\nlet firstPage = alias?", StringComparison.Ordinal)),
            Caller("Bad", named.Replace("let items = secondOutcome?",
                "let alias = secondOutcome\nlet items = alias?", StringComparison.Ordinal)),
            Caller("Bad", inline, writerBatch: Batch(Outside, "firstItems")),
            Caller("Bad", named, writerBatch: ""),
            Caller("Bad", named.Replace("reader.second(message.first,",
                "reader.second((" + Invoke + ")?,", StringComparison.Ordinal)),
            Caller("Bad", named, invoke: "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        var earlySecond = DSharpCompiler.Compile(module + Caller("BadScope", named,
            guard.Replace("firstBlocked", "items == items", StringComparison.Ordinal)), path);
        Assert.True(earlySecond.CSharp is null && earlySecond.Diagnostics.Any(diagnostic =>
            diagnostic.Code == "DS2007" && diagnostic.Path == path),
            $"Expected second-reader bindings to stay out of the earlier guard: {string.Join("; ", earlySecond.Diagnostics)}");

        const string checks = """
            async Task RefuseBeforeSecond(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("refusedBetweenBatches", Result(pending), expected),
                    "the typed refusal must precede the required second reader and Invoke");
            }
            await RefuseBeforeSecond(Request(first: 77, readOpen: 0, writerOpen: 0), "between batches declined");
            await RefuseBeforeSecond(Request(first: -1, readOpen: 0, writerOpen: 0), "first reader refused");
            await Refuse(handle, Request(first: 77, decline: 10, readOpen: 0, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 77, decline: 8, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 77, decline: 9, readOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 74, readOpen: 99));
            """;
        await AssertGeneratedExecution(compiled, path, ["NamedDirect", "InlineDirect", "NamedRelay", "InlineRelay"], checks);
    }

    [Fact]
    public async Task AReleasedFirstReaderMayGuardAnOptionalSecondBatch()
    {
        const string path = "optional-second-guard.ds";
        const string reader = """

            type GuardedPage { values: (List<int>, bool) }
            resource GuardedReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<GuardedPage, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(GuardedPage { values = (items, seed == 42) })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openGuardedReader(divisor: int, cleanup: int): GuardedReader { GuardedReader(84 / divisor, cleanup) }
            fn optionalGuardRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstRead = "using reader = openGuardedReader(" +
            "if message.first < 0 { message.first } else { if message.first == 4 { 2 } else { 1 } }, " +
            "if message.first == 7 || message.first < 0 && message.decline == 65 { 1 } else { 0 }) { await reader.read(2, 3) }";
        const string secondRead = "using reader = openGuardedReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string firstNamed = "let firstOutcome = " + firstRead + "\nlet firstPage = firstOutcome?";
        const string firstInline = "let firstPage = (" + firstRead + ")?";
        const string secondNamed = "let secondOutcome = " + secondRead + "\nlet secondPage = secondOutcome?";
        const string secondInline = "let secondPage = (" + secondRead + ")?";
        const string firstWriter = """
            (using writer = openWriter(1, if message.first == 8 { 1 } else { 0 }) {
                await writer.put(item, if message.first == 9 { 2 } else { 0 })
            })?
            """;
        const string shouldReturn = "message.second == 88 || firstBlocked && message.second == 89";
        const string guard = "if " + shouldReturn + " { return Error(\"early batch refusal\") } else { () }";
        const string reversedGuard = "if !(" + shouldReturn + ") { () } else { return Error(\"early batch refusal\") }";
        const string secondGuard = "\nif blocked { return Error(\"second batch declined\") } else { () }\n";

        static string FirstBatch(string binding) => binding + "\nlet (firstItems, firstBlocked) = firstPage.values\n" + Batch(firstWriter, "firstItems");
        static string SecondBatch(string binding, string source = "items") => binding +
            "\nlet (items, blocked) = secondPage.values" + secondGuard + Batch(Outside, source);
        static string Select(string batch, bool reversed = false, string skip = "()") => reversed
            ? "if !firstBlocked {\n" + batch + "\n} else { " + skip + " }"
            : "if firstBlocked { " + skip + " } else {\n" + batch + "\n}";
        static string Caller(string name, string first, string optional, string gate = guard, string invoke = Invoke) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{first}}
                {{gate}}
                {{optional}}
                {{invoke}}
            } }
            """;

        var first = FirstBatch(firstNamed);
        var inlineFirst = FirstBatch(firstInline);
        var second = SecondBatch(secondNamed);
        var optional = Select(second);
        var reversed = Select(SecondBatch(secondInline), reversed: true);
        var module = Module + Relay + reader;
        var control = DSharpCompiler.Compile(module + Caller("DirectControl", first, optional, gate: "") +
            Caller("RelayControl", inlineFirst, reversed, gate: "", invoke: RelayInvoke), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0,
            $"Expected both optional-second controls: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("NamedDirect", first, optional) +
            Caller("InlineDirect", inlineFirst, reversed, reversedGuard) +
            Caller("NamedRelay", first, optional, invoke: RelayInvoke) +
            Caller("InlineRelay", inlineFirst, reversed, reversedGuard, RelayInvoke), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected a released first-reader guard before the optional second batch: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", first, optional, guard.Replace("message.second == 88", "identity(message.second) == 88", StringComparison.Ordinal)),
            Caller("Bad", first, optional, guard + "\n" + guard),
            Caller("Bad", FirstBatch(firstNamed.Replace("let firstPage = firstOutcome?",
                "let alias = firstOutcome\nlet firstPage = alias?", StringComparison.Ordinal)), optional),
            Caller("Bad", first, Select(SecondBatch(secondNamed.Replace("let secondPage = secondOutcome?",
                "let alias = secondOutcome\nlet secondPage = alias?", StringComparison.Ordinal)))),
            Caller("Bad", first, Select(SecondBatch(secondNamed, "firstItems")), invoke: RelayInvoke),
            Caller("Bad", first, Select(second, skip: "using writer = openWriter(1, 0) { (await writer.put(2, 0))? }")),
            Caller("Bad", first, Select(second.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal))),
            Caller("Bad", first, optional, guard.Replace("Error(\"early batch refusal\")", Invoke, StringComparison.Ordinal)),
            Caller("Bad", first, optional, invoke: "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        var outsideArm = DSharpCompiler.Compile(module + Caller("BadScope", first, optional,
            guard.Replace(shouldReturn, "blocked", StringComparison.Ordinal)), path);
        Assert.True(outsideArm.CSharp is null && outsideArm.Diagnostics.Any(diagnostic =>
            diagnostic.Code == "DS2007" && diagnostic.Path == path),
            $"Expected the second reader binding to stay in its arm: {string.Join("; ", outsideArm.Diagnostics)}");

        const string checks = """
            async Task RefuseBatch(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("optionalGuardRefused", Result(pending), expected),
                    "the typed refusal must prevent Invoke");
            }
            await Accept(handle, Request(first: 4, readOpen: 0, readCleanup: 1, writerOpen: 0));
            await RefuseBatch(Request(second: 88, readOpen: 0, writerOpen: 0), "early batch refusal");
            await RefuseBatch(Request(first: 4, second: 89, readOpen: 0, writerOpen: 0), "early batch refusal");
            await RefuseBatch(Request(first: -1, second: 88, readOpen: 0), "reader refused");
            await RefuseBatch(Request(readOpen: -1, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(readOpen: 2, writerOpen: 0), "second batch declined");
            await Refuse(handle, Request(first: 9, second: 88, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 7, second: 88, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 8, second: 88, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -2, second: 88, decline: 65, readOpen: 0));
            await Reject<OverflowException>(handle, Request(readOpen: 2, readCleanup: 1, writerOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["NamedDirect", "InlineDirect", "NamedRelay", "InlineRelay"], checks);
    }

    [Fact]
    public async Task ReleasedReaderDataMayDefineNextBatchSettings()
    {
        const string path = "inter-batch-values.ds";
        const string reader = """

            type SettingsPage { values: (List<int>, bool) }
            resource SettingsReader(seed: int, cleanup: int) {
                async first(value: int): Result<SettingsPage, string> {
                    if seed < 0 { Error("first reader refused") }
                    else { Success(SettingsPage { values = ([await later(2), 3], value == 77) }) }
                }
                async read(first: int, second: int): Result<List<int>, string> {
                    let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                    Success(items)
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openSettingsReader(divisor: int, cleanup: int): SettingsReader { SettingsReader(84 / divisor, cleanup) }
            fn settingsRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstRead = "let firstOutcome = using reader = openSettingsReader(" +
            "if message.first < 0 { message.first } else { 1 }, " +
            "if message.first == 77 && message.decline == 8 { 1 } else { 0 }) { await reader.first(message.first) }";
        const string firstBatch = firstRead + "\n" + """
            let firstPage = firstOutcome?
            let (firstItems, firstBlocked) = firstPage.values
            for item in firstItems {
                (using writer = openWriter(1, if message.first == 77 && message.decline == 9 { 1 } else { 0 }) {
                    await writer.put(item, if message.first == 77 && message.decline == 10 { 2 } else { 0 })
                })?
            }
            """;
        const string divisor = "if firstBlocked { 1 } else { message.readOpen }";
        const string refusal = "firstBlocked && message.second == 88";
        const string skip = "firstBlocked && message.second == 89";
        const string settings = "let secondOpen = " + divisor + "\nlet refuse = " + refusal;
        const string optionalSettings = settings + "\nlet skipSecond = " + skip;

        static string Guard(string condition) =>
            "if " + condition + " { return Error(\"between batches declined\") } else { () }";
        static string Second(string open, bool named, string source = "items")
        {
            var read = "using reader = openSettingsReader(" + open + ", message.readCleanup)" +
                " { await reader.read(message.first, message.second) }";
            var binding = named ? "let secondOutcome = " + read + "\nlet items = secondOutcome?" :
                "let items = (" + read + ")?";
            return binding + "\n" + Batch(Outside, source);
        }
        static string Optional(string condition, string batch, bool reverse = false) => reverse
            ? "if !(" + condition + ") {\n" + batch + "\n} else { () }"
            : "if " + condition + " { () } else {\n" + batch + "\n}";
        static string Caller(string name, string second, string locals = settings, string condition = "refuse",
            string invoke = Invoke, string first = firstBatch) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{first}}
                {{locals}}
                {{Guard(condition)}}
                {{second}}
                {{invoke}}
            } }
            """;

        var module = Module + Relay + reader;
        var controls = DSharpCompiler.Compile(module +
            Caller("RequiredControl", Second(divisor, named: true), locals: "", condition: refusal) +
            Caller("OptionalControl", Optional(skip, Second(divisor, named: false), reverse: true),
                locals: "", condition: refusal, invoke: RelayInvoke), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected inline guard and acquisition controls: {string.Join("; ", controls.Diagnostics)}");
        var required = Second("secondOpen", named: true);
        var optional = Optional("skipSecond", Second("secondOpen", named: false), reverse: true);
        var compiled = DSharpCompiler.Compile(module +
            Caller("RequiredDirect", required) +
            Caller("RequiredRelay", Second("secondOpen", named: false), invoke: RelayInvoke) +
            Caller("OptionalDirect", optional, locals: optionalSettings) +
            Caller("OptionalRelay", Optional("skipSecond", required), locals: optionalSettings, invoke: RelayInvoke), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected checked immutable values between completed batches: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", required, locals: settings.Replace(divisor, "identity(message.readOpen)", StringComparison.Ordinal)),
            Caller("Bad", required, locals: settings + "\nlet copied = firstOutcome"),
            Caller("Bad", Second("secondOpen", named: false, source: "copied"),
                locals: settings + "\nlet copied = firstItems"),
            Caller("Bad", required, first: firstBatch.Replace("let firstPage = firstOutcome?",
                "let alias = firstOutcome\nlet firstPage = alias?", StringComparison.Ordinal)),
            Caller("Bad", required.Replace("let items = secondOutcome?",
                "let alias = secondOutcome\nlet items = alias?", StringComparison.Ordinal)),
            Caller("Bad", Guard("refuse") + "\n" + required),
            Caller("Bad", required.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Caller("Bad", optional, locals: optionalSettings,
                invoke: "await relay(2, message with { first = 0 })"),
            Caller("Bad", "")
        ];
        AssertOwnershipErrors(module, path, rejected);
        var outsideScope = DSharpCompiler.Compile(module + Caller("BadScope", optional,
            optionalSettings.Replace(divisor, "if items == items { 1 } else { 2 }", StringComparison.Ordinal)), path);
        Assert.True(outsideScope.CSharp is null && outsideScope.Diagnostics.Any(diagnostic =>
            diagnostic.Code == "DS2007" && diagnostic.Path == path),
            $"Expected the inter-batch bindings to have no access to the second reader's items: {string.Join("; ", outsideScope.Diagnostics)}");

        const string checks = """
            async Task RefuseBeforeSecond(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("settingsRefused", Result(pending), expected),
                    "the typed refusal must precede the next acquisition and Invoke");
            }
            await Accept(handle, Request(first: 77, readOpen: 0));
            await RefuseBeforeSecond(Request(first: 77, second: 88, readOpen: 0, readCleanup: 1), "between batches declined");
            await RefuseBeforeSecond(Request(first: -1, readOpen: 0), "first reader refused");
            await Refuse(handle, Request(first: 77, second: 88, decline: 10, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 77, second: 88, decline: 8, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 77, second: 88, decline: 9, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 77, readOpen: 0, readCleanup: 1));
            """;
        const string skipChecks = checks + """

            await Accept(handle, Request(first: 77, second: 89, readOpen: 0, readCleanup: 1, writerOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["RequiredDirect", "RequiredRelay"], checks);
        await AssertGeneratedExecution(compiled, path, ["OptionalDirect", "OptionalRelay"], skipChecks);
    }

    [Fact]
    public async Task OptionalFirstBatchMayBindTheRequiredReadersSettings()
    {
        const string path = "optional-first-values.ds";
        const string reader = """

            resource SettingsReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<List<int>, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(items)
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openSettingsReader(divisor: int, cleanup: int): SettingsReader { SettingsReader(84 / divisor, cleanup) }
            fn settingsRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstRead = "using reader = openSettingsReader(" +
            "if message.first == 4 { 0 } else { if message.first < 0 { message.first } else { 1 } }, " +
            "if message.first == 7 || message.first < 0 && message.decline == 65 { 1 } else { 0 }) { await reader.read(2, 3) }";
        const string requiredRead = "using reader = openSettingsReader(nextReader, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string firstNamed = "let firstOutcome = " + firstRead + "\nlet firstItems = firstOutcome?";
        const string firstInline = "let firstItems = (" + firstRead + ")?";
        const string requiredNamed = "let requiredOutcome = " + requiredRead + "\nlet items = requiredOutcome?";
        const string requiredInline = "let items = (" + requiredRead + ")?";
        const string firstWriter = """
            (using writer = openWriter(1, if message.first == 8 { 1 } else { 0 }) {
                await writer.put(item, if message.first == 9 { 2 } else { 0 })
            })?
            """;
        const string bindings = """
            let refuse = message.second == 88
            let requestedReader = message.readOpen
            let nextReader = if message.first == 4 && requestedReader == 0 { 1 } else { requestedReader }
            """;
        const string guard = "if refuse { return Error(\"second batch declined\") } else { () }";
        const string reversedGuard = "if !refuse { () } else { return Error(\"second batch declined\") }";
        const string settings = bindings + "\n" + guard;
        static string FirstBatch(string binding) => binding + "\n" + Batch(firstWriter, "firstItems");
        static string Select(string batch, bool reversed = false) => reversed
            ? "if message.first != 4 {\n" + batch + "\n} else { () }"
            : "if message.first == 4 { () } else {\n" + batch + "\n}";
        static string Caller(string name, string first, string required, string prepare = settings, string invoke = Invoke) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{first}}
                {{prepare}}
                {{required}}
                {{invoke}}
            } }
            """;

        var first = FirstBatch(firstNamed);
        var optional = Select(first);
        var reversed = Select(FirstBatch(firstInline), reversed: true);
        var required = requiredNamed + "\n" + Batch(Outside);
        var inline = requiredInline + "\n" + Batch(Outside);
        var module = Module + Relay + reader;
        var control = DSharpCompiler.Compile(module + Caller("DirectControl", optional,
            required.Replace("nextReader", "message.readOpen", StringComparison.Ordinal),
            guard.Replace("refuse", "message.second == 88", StringComparison.Ordinal)) +
            Caller("RelayControl", reversed, inline.Replace("nextReader", "message.readOpen", StringComparison.Ordinal),
                reversedGuard.Replace("!refuse", "message.second != 88", StringComparison.Ordinal), RelayInvoke), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0,
            $"Expected both inline guard and acquisition controls: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("NamedDirect", optional, required) +
            Caller("InlineDirect", reversed, inline, bindings + "\n" + reversedGuard) +
            Caller("NamedRelay", optional, required, invoke: RelayInvoke) +
            Caller("InlineRelay", reversed, inline, bindings + "\n" + reversedGuard, RelayInvoke), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected pure common bindings between the checked batches: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", optional, required, settings.Replace("= message.readOpen", "= identity(message.readOpen)", StringComparison.Ordinal)),
            Caller("Bad", optional, required, settings.Replace("message.second == 88", "identity(message.second) == 88", StringComparison.Ordinal)),
            Caller("Bad", optional, requiredNamed),
            Caller("Bad", Select(first.Replace("let firstItems = firstOutcome?",
                "let alias = firstOutcome\nlet firstItems = alias?", StringComparison.Ordinal)), required),
            Caller("Bad", optional, required.Replace("let items = requiredOutcome?",
                "let alias = requiredOutcome\nlet items = alias?", StringComparison.Ordinal)),
            Caller("Bad", optional, required.Replace("in items", "in [2, 3]", StringComparison.Ordinal), invoke: RelayInvoke),
            Caller("Bad", optional, required.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Caller("Bad", optional, required, settings + "\n" + guard),
            Caller("Bad", optional, required, invoke: "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        var outsideArm = DSharpCompiler.Compile(module + Caller("BadScope", optional, required,
            settings.Replace("message.second == 88", "firstItems == firstItems", StringComparison.Ordinal)), path);
        Assert.True(outsideArm.CSharp is null && outsideArm.Diagnostics.Any(diagnostic =>
            diagnostic.Code == "DS2007" && diagnostic.Path == path),
            $"Expected the first reader binding to stay in its arm: {string.Join("; ", outsideArm.Diagnostics)}");

        const string checks = """
            async Task RefuseBatch(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("settingsRefused", Result(pending), expected),
                    "a typed refusal must prevent Invoke");
            }
            await Accept(handle, Request(first: 4, readOpen: 0));
            await RefuseBatch(Request(first: 4, second: 88, readOpen: 0, readCleanup: 1), "second batch declined");
            await RefuseBatch(Request(second: 88, readOpen: 0), "second batch declined");
            await RefuseBatch(Request(first: -1, second: 88, readOpen: 0), "reader refused");
            await RefuseBatch(Request(first: 4, readOpen: -1, writerOpen: 0), "reader refused");
            await Refuse(handle, Request(first: 9, second: 88, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 7, second: 88, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 8, second: 88, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -2, second: 88, decline: 65, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 4, readOpen: 0, readCleanup: 1));
            """;
        await AssertGeneratedExecution(compiled, path, ["NamedDirect", "InlineDirect", "NamedRelay", "InlineRelay"], checks);
    }

    [Fact]
    public async Task ReleasedReaderDataMayDefineCheckedWriterSettings()
    {
        const string path = "checked-writer-settings.ds";
        const string reader = """

            type WriterPage { values: (List<int>, bool) }
            resource WriterSettingsReader(seed: int, cleanup: int) {
                async first(): Result<List<int>, string> {
                    if seed < 0 { Error("reader refused") } else { Success([await later(2), 3]) }
                }
                async read(first: int, second: int): Result<WriterPage, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(WriterPage { values = (items, seed == 42) })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openWriterSettingsReader(divisor: int, cleanup: int): WriterSettingsReader {
                WriterSettingsReader(84 / divisor, cleanup)
            }
            fn writerSettingsRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string first = "let firstOutcome = using reader = openWriterSettingsReader(" +
            "if message.first < 0 { message.first } else { 1 }, if message.first == 7 { 1 } else { 0 })" +
            " { await reader.first() }\nlet firstItems = firstOutcome?\n" +
            "for item in firstItems { (using writer = openWriter(1, 0) { await writer.put(item, 0) })? }";
        const string secondRead = "using reader = openWriterSettingsReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string named = "let secondOutcome = " + secondRead + "\nlet secondPage = secondOutcome?";
        const string inline = "let secondPage = (" + secondRead + ")?";
        const string refuse = "blocked && message.second == 77";
        const string divisor = "if blocked { 1 } else { message.writerOpen }";
        const string bindings = "let refuseWriters = " + refuse + "\nlet writerDivisor = " + divisor;
        const string guard = "if refuseWriters { return Error(\"writer batch declined\") } else { () }";
        const string reversedGuard = "if !refuseWriters { () } else { return Error(\"writer batch declined\") }";

        static string Second(string binding, string locals = bindings, string gate = guard,
            string open = "writerDivisor", string source = "items", string operation = Write) =>
            binding + "\nlet (items, blocked) = secondPage.values\n" + locals + "\n" + gate + "\n" +
            Batch("(using writer = openWriter(" + open + ", message.writerCleanup) { " + operation + " })?", source);
        static string Optional(string body, bool reverse = false) => reverse
            ? "if message.first != 4 {\n" + body + "\n} else { () }"
            : "if message.first == 4 { () } else {\n" + body + "\n}";
        static string Caller(string name, string batch, string invoke = Invoke) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{first}}
                {{batch}}
                {{invoke}}
            } }
            """;

        var module = Module + Relay + reader;
        var inlineGuard = guard.Replace("refuseWriters", refuse, StringComparison.Ordinal);
        var controls = DSharpCompiler.Compile(module +
            Caller("RequiredControl", Second(named, locals: "", gate: inlineGuard, open: divisor)) +
            Caller("OptionalControl", Optional(Second(inline, locals: "", gate: inlineGuard, open: divisor)), RelayInvoke), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected inline writer setup and guard controls: {string.Join("; ", controls.Diagnostics)}");

        var required = Second(named);
        var optional = Optional(Second(inline, gate: reversedGuard), reverse: true);
        var compiled = DSharpCompiler.Compile(module +
            Caller("RequiredDirect", required) +
            Caller("RequiredRelay", Second(inline, gate: reversedGuard), RelayInvoke) +
            Caller("OptionalDirect", optional) +
            Caller("OptionalRelay", Optional(required), RelayInvoke), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected checked writer inputs from a released reader: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", Second(named, locals: bindings.Replace(divisor, "identity(message.writerOpen)", StringComparison.Ordinal))),
            Caller("Bad", Second(named, locals: bindings.Replace(refuse, "identity(message.second) == 77", StringComparison.Ordinal))),
            Caller("Bad", Second(named, locals: bindings + "\nlet copied = items", source: "copied")),
            Caller("Bad", Optional(Second(named, source: "firstItems")), RelayInvoke),
            Caller("Bad", Second(named.Replace("let secondPage = secondOutcome?",
                "let alias = secondOutcome\nlet secondPage = alias?", StringComparison.Ordinal))),
            Caller("Bad", Second(inline, gate: guard + "\n" + guard)),
            Caller("Bad", Second(named, operation: Write.Replace("item,", "(" + Invoke + ")?,", StringComparison.Ordinal))),
            Caller("Bad", optional, "await relay(2, message with { first = 0 })"),
            Caller("Bad", required.Replace(Batch("(using writer = openWriter(writerDivisor, message.writerCleanup) { " + Write + " })?"),
                "()", StringComparison.Ordinal))
        ];
        AssertOwnershipErrors(module, path, rejected);
        var outsideArm = DSharpCompiler.Compile(module + Caller("BadScope", optional, guard + "\n" + RelayInvoke), path);
        Assert.True(outsideArm.CSharp is null && outsideArm.Diagnostics.Any(diagnostic =>
            diagnostic.Code == "DS2007" && diagnostic.Path == path),
            $"Expected the writer settings to stay inside the selected arm: {string.Join("; ", outsideArm.Diagnostics)}");

        const string checks = """
            async Task RefuseBeforeWriters(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("writerSettingsRefused", Result(pending), expected),
                    "the refusal must precede the writer and Invoke");
            }
            await Accept(handle, Request(readOpen: 2, writerOpen: 0));
            await RefuseBeforeWriters(Request(second: 77, readOpen: 2, writerOpen: 0, writerCleanup: 1), "writer batch declined");
            await RefuseBeforeWriters(Request(readOpen: -1, writerOpen: 0), "reader refused");
            await RefuseBeforeWriters(Request(first: -1, readOpen: 0), "reader refused");
            await Reject<OverflowException>(handle, Request(second: 77, readOpen: 2, readCleanup: 1, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(readOpen: 2, writerOpen: 0, writerCleanup: 1));
            await Reject<OverflowException>(handle, Request(first: 7, readOpen: 0, writerOpen: 0));
            """;
        const string skipChecks = checks + """

            await Accept(handle, Request(first: 4, readOpen: 0, readCleanup: 1, writerOpen: 0, writerCleanup: 1));
            """;
        await AssertGeneratedExecution(compiled, path, ["RequiredDirect", "RequiredRelay"], checks);
        await AssertGeneratedExecution(compiled, path, ["OptionalDirect", "OptionalRelay"], skipChecks);
    }

    [Fact]
    public async Task ReleasedReaderGuardMayPrecedeWriterSettings()
    {
        const string path = "post-guard.ds";
        const string reader = """

            type WriterPage { values: (List<int>, bool) }
            resource WriterSettingsReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<WriterPage, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(WriterPage { values = (items, seed == 42) })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openWriterSettingsReader(divisor: int, cleanup: int): WriterSettingsReader { WriterSettingsReader(84 / divisor, cleanup) }
            fn writerSettingsRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstRead = "using reader = openWriterSettingsReader(" +
            "if message.first < 0 { message.first } else { if message.first == 4 { 2 } else { 1 } }, " +
            "if message.first == 7 { 1 } else { 0 }) { await reader.read(2, 3) }";
        const string secondRead = "using reader = openWriterSettingsReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string firstNamed = "let firstOutcome = " + firstRead + "\nlet firstPage = firstOutcome?";
        const string firstInline = "let firstPage = (" + firstRead + ")?";
        const string secondNamed = "let secondOutcome = " + secondRead + "\nlet secondPage = secondOutcome?";
        const string secondInline = "let secondPage = (" + secondRead + ")?";
        const string firstWriter = """
            (using writer = openWriter(1, if message.first == 8 { 1 } else { 0 }) {
                await writer.put(item, if message.first == 9 { 2 } else { 0 })
            })?
            """;
        const string writerGuard = "if refuseWriters { return Error(\"writer batch declined\") } else { () }";
        const string settings = """
            let requestedWriter = message.writerOpen
            let divisor = if blocked { 2 } else { requestedWriter }
            """;
        const string writerWithSettings = "(using writer = openWriter(divisor, message.writerCleanup) { " + Write + " })?";
        static string FirstBatch(string binding) => binding +
            "\nlet (firstItems, firstBlocked) = firstPage.values\n" + Batch(firstWriter, "firstItems");
        static string SecondBatch(string binding, bool before = false, string source = "items") => binding +
            "\nlet (items, blocked) = secondPage.values\nlet refuseWriters = blocked && message.second == 77\n" +
            (before ? settings + "\n" + writerGuard : writerGuard + "\n" + settings) + "\n" + Batch(writerWithSettings, source);
        static string Select(string batch, bool reversed = false) => reversed
            ? "if !firstBlocked {\n" + batch + "\n} else { () }"
            : "if firstBlocked { () } else {\n" + batch + "\n}";
        static string Caller(string name, string first, string second, string invoke = Invoke) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{first}}
                {{second}}
                {{invoke}}
            } }
            """;

        var first = FirstBatch(firstNamed);
        var inlineFirst = FirstBatch(firstInline);
        var second = SecondBatch(secondNamed);
        var inline = SecondBatch(secondInline);
        var module = Module + Relay + reader;
        var control = DSharpCompiler.Compile(module + Caller("DirectControl", first, SecondBatch(secondNamed, before: true)) +
            Caller("RelayControl", inlineFirst, Select(SecondBatch(secondInline, before: true)), RelayInvoke), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0,
            $"Expected the before-guard controls to compile: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("RequiredDirect", first, second) +
            Caller("RequiredRelay", inlineFirst, inline, RelayInvoke) + Caller("OptionalDirect", first, Select(second)) +
            Caller("OptionalRelay", inlineFirst, Select(inline, reversed: true), RelayInvoke), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected pure writer settings on the continuing path: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", first, second.Replace("= message.writerOpen", "= identity(message.writerOpen)", StringComparison.Ordinal)),
            Caller("Bad", first, SecondBatch(secondNamed, source: "firstItems")),
            Caller("Bad", first, second.Replace("for item in items", "let alias = items\nfor item in alias", StringComparison.Ordinal)),
            Caller("Bad", first, SecondBatch(secondNamed.Replace("let secondPage = secondOutcome?",
                "let alias = secondOutcome\nlet secondPage = alias?", StringComparison.Ordinal))),
            Caller("Bad", first, second.Replace(Batch(writerWithSettings), "()", StringComparison.Ordinal)),
            Caller("Bad", first, second.Replace(writerGuard, writerGuard + "\n" + writerGuard, StringComparison.Ordinal)),
            Caller("Bad", first, second.Replace(Write, "let ignored = " + Invoke + "\n" + Write, StringComparison.Ordinal)),
            Caller("Bad", first, Select(second), "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        var beforeBinding = DSharpCompiler.Compile(module + Caller("BadScope", first,
            second.Replace("if refuseWriters", "if divisor == 0", StringComparison.Ordinal)), path);
        Assert.True(beforeBinding.CSharp is null && beforeBinding.Diagnostics.Any(diagnostic =>
            diagnostic.Code == "DS2007" && diagnostic.Path == path),
            $"Expected writer settings to be unavailable before their binding: {string.Join("; ", beforeBinding.Diagnostics)}");

        const string checks = """
            async Task RefuseBatch(object request, string expected)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("writerSettingsRefused", Result(pending), expected),
                    "a reader or guard refusal must prevent Invoke");
            }
            await Accept(handle, Request(readOpen: 2, writerOpen: 0));
            await RefuseBatch(Request(second: 77, readOpen: 2, writerOpen: 0, writerCleanup: 1), "writer batch declined");
            await RefuseBatch(Request(readOpen: -1, writerOpen: 0), "reader refused");
            await RefuseBatch(Request(first: -1, readOpen: 0), "reader refused");
            await Refuse(handle, Request(first: 9, readOpen: 0));
            await Reject<OverflowException>(handle, Request(second: 77, readOpen: 2, readCleanup: 1, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 7, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 8, readOpen: 0));
            if (name == names[2] || name == names[3])
                await Accept(handle, Request(first: 4, readOpen: 0, readCleanup: 1, writerOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["RequiredDirect", "RequiredRelay", "OptionalDirect", "OptionalRelay"], checks);
    }

    [Fact]
    public async Task EachItemMayBindSettingsBeforeAcquiringItsWriter()
    {
        const string path = "per-item-writer-inputs.ds";
        const string reader = """

            resource BatchReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<List<int>, string> {
                    let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                    Success(items)
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openBatchReader(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            """;
        const string first = """
            let firstOutcome = using reader = openBatchReader(1, 0) { await reader.read(2, 3) }
            let firstItems = firstOutcome?
            for item in firstItems { (using writer = openWriter(1, 0) { await writer.put(item, 0) })? }
            """;
        const string secondRead = "using reader = openBatchReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string named = "let secondOutcome = " + secondRead + "\nlet items = secondOutcome?";
        const string inline = "let items = (" + secondRead + ")?";
        const string preferOverride = "message.first == 77 && item != 5";
        const string inlineDivisor = "if " + preferOverride + " { 1 } else { message.writerOpen }";
        const string settings = "let overrideWriter = " + preferOverride + "\n" +
            "let itemDivisor = if overrideWriter { 1 } else { message.writerOpen }";

        static string Loop(string locals = settings, string divisor = "itemDivisor", string source = "items",
            string operation = Write) =>
            "for item in " + source + " {\n" + locals + "\n(using writer = openWriter(" + divisor +
            ", message.writerCleanup) { " + operation + " })?\n}";
        static string Optional(string batch, bool reverse = false) => reverse
            ? "if message.first != 4 {\n" + batch + "\n} else { () }"
            : "if message.first == 4 { () } else {\n" + batch + "\n}";
        static string Caller(string name, string batch, string invoke = Invoke) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{first}}
                {{batch}}
                {{invoke}}
            } }
            """;

        var module = Module + Relay + reader;
        var directControl = named + "\n" + Loop(locals: "", divisor: inlineDivisor);
        var relayControl = inline + "\n" + Loop(locals: "", divisor: inlineDivisor);
        var controls = DSharpCompiler.Compile(module + Caller("RequiredControl", directControl) +
            Caller("OptionalControl", Optional(relayControl), RelayInvoke), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the inline per-item writer controls: {string.Join("; ", controls.Diagnostics)}");

        var required = named + "\n" + Loop();
        var optional = Optional(inline + "\n" + Loop(), reverse: true);
        var compiled = DSharpCompiler.Compile(module + Caller("RequiredDirect", required) +
            Caller("RequiredRelay", inline + "\n" + Loop(), RelayInvoke) +
            Caller("OptionalDirect", optional) + Caller("OptionalRelay", Optional(required), RelayInvoke), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected pure per-item data before writer acquisition: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", named + "\n" + Loop(locals: "let itemDivisor = identity(item)")),
            Caller("Bad", named + "\n" + Loop(locals: "let itemDivisor = (" + Invoke + ")?")),
            Caller("Bad", named + "\nfor item in items {\n" + settings + "\n()\n}"),
            Caller("Bad", named + "\nlet copied = items\n" + Loop(source: "copied")),
            Caller("Bad", Optional(named + "\n" + Loop(source: "firstItems")), RelayInvoke),
            Caller("Bad", named.Replace("let items = secondOutcome?",
                "let alias = secondOutcome\nlet items = alias?", StringComparison.Ordinal) + "\n" + Loop()),
            Caller("Bad", named + "\n" + Loop(locals: "let fake: Result<int, string> = Success(item)\nlet itemDivisor = fake?")),
            Caller("Bad", named + "\n" + Loop(operation: Write.Replace("item,",
                "(" + Invoke + ")?,", StringComparison.Ordinal))),
            Caller("Bad", optional, "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        var escaped = DSharpCompiler.Compile(module + Caller("BadScope", required,
            "if itemDivisor == 0 { return Error(\"out of scope\") } else { () }\n" + RelayInvoke), path);
        Assert.True(escaped.CSharp is null && escaped.Diagnostics.Any(diagnostic =>
            diagnostic.Code == "DS2007" && diagnostic.Path == path),
            $"Expected writer settings to stay within their iteration: {string.Join("; ", escaped.Diagnostics)}");

        const string checks = """
            await Accept(handle, Request(first: 77, second: 4, writerOpen: 0));
            await Refuse(handle, Request(first: 77, second: 5, decline: 77, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 77, second: 5, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 77, second: 5, decline: 77, writerOpen: 0, writerCleanup: 1));
            """;
        const string skipChecks = checks + """

            await Accept(handle, Request(first: 4, readOpen: 0, readCleanup: 1, writerOpen: 0, writerCleanup: 1));
            """;
        await AssertGeneratedExecution(compiled, path, ["RequiredDirect", "RequiredRelay"], checks);
        await AssertGeneratedExecution(compiled, path, ["OptionalDirect", "OptionalRelay"], skipChecks);
    }

    [Fact]
    public async Task ReaderOwnedItemMayRefuseBeforeWriterAcquisition()
    {
        const string path = "per-item-typed-guard.ds";
        const string reader = """

            resource BatchReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<List<int>, string> {
                    let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                    Success(items)
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openBatchReader(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            fn itemRefused(result: Result<int, string>): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == "item refused"
                }
            }
            """;
        const string first = """
            let firstOutcome = using reader = openBatchReader(1, 0) { await reader.read(2, 3) }
            let firstItems = firstOutcome?
            for item in firstItems { (using writer = openWriter(1, 0) { await writer.put(item, 0) })? }
            """;
        const string secondRead = "using reader = openBatchReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string named = "let secondOutcome = " + secondRead + "\nlet items = secondOutcome?";
        const string inline = "let items = (" + secondRead + ")?";
        const string settings = "let itemDivisor = if item == 3 && message.second == 77 { 1 } else { message.writerOpen }";
        const string guard = """
            let refuseItem = item == 77
            if refuseItem { return Error("item refused") } else { () }
            """;
        const string writer = "(using writer = openWriter(itemDivisor, message.writerCleanup) { " + Write + " })?";

        static string Loop(string condition = guard, string source = "items", string action = writer) =>
            "for item in " + source + " {\n" + settings + "\n" + condition + "\n" + action + "\n}";
        static string Optional(string batch, bool reverse = false) => reverse
            ? "if message.first != 4 {\n" + batch + "\n} else { () }"
            : "if message.first == 4 { () } else {\n" + batch + "\n}";
        static string Caller(string name, string batch, string invoke = Invoke) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{first}}
                {{batch}}
                {{invoke}}
            } }
            """;

        var module = Module + Relay + reader;
        var controls = DSharpCompiler.Compile(module + Caller("RequiredControl", named + "\n" + Loop(condition: "")) +
            Caller("OptionalControl", Optional(inline + "\n" + Loop(condition: "")), RelayInvoke), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the unguarded writer controls: {string.Join("; ", controls.Diagnostics)}");

        var required = named + "\n" + Loop();
        var optional = Optional(inline + "\n" + Loop(), reverse: true);
        var compiled = DSharpCompiler.Compile(module + Caller("RequiredDirect", required) +
            Caller("RequiredRelay", inline + "\n" + Loop(), RelayInvoke) +
            Caller("OptionalDirect", optional) + Caller("OptionalRelay", Optional(required), RelayInvoke), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected the item guard before writer acquisition: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", named + "\n" + Loop(condition: guard.Replace("= item == 77",
                "= identity(item) == 77", StringComparison.Ordinal))),
            Caller("Bad", named + "\n" + Loop(condition: guard.Replace("Error(\"item refused\")",
                Invoke, StringComparison.Ordinal))),
            Caller("Bad", named + "\n" + Loop(source: "[message.first, message.second]")),
            Caller("Bad", named + "\nlet copied = items\n" + Loop(source: "copied")),
            Caller("Bad", named.Replace("let items = secondOutcome?",
                "let alias = secondOutcome\nlet items = alias?", StringComparison.Ordinal) + "\n" + Loop()),
            Caller("Bad", named + "\n" + Loop(action: "()")),
            Caller("Bad", optional, "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);
        var unbound = DSharpCompiler.Compile(module + Caller("BadScope", named + "\n" +
            Loop(condition: guard.Replace("= item == 77", "= unavailable == 77", StringComparison.Ordinal))), path);
        Assert.True(unbound.CSharp is null && unbound.Diagnostics.Any(diagnostic =>
            diagnostic.Code == "DS2007" && diagnostic.Path == path),
            $"Expected an unbound item guard name: {string.Join("; ", unbound.Diagnostics)}");

        const string checks = """
            async Task RefuseItem(object request)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("itemRefused", Result(pending)),
                    "the item guard must refuse before acquiring its writer and prevent Invoke");
            }
            await RefuseItem(Request(first: 77, writerOpen: 0, writerCleanup: 1));
            await RefuseItem(Request(second: 77, writerOpen: 0));
            await Refuse(handle, Request(second: 77, decline: 3, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 77, readCleanup: 1, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(second: 77, decline: 3, writerOpen: 0, writerCleanup: 1));
            if (name == names[2] || name == names[3])
                await Accept(handle, Request(first: 4, second: 77, readOpen: 0, readCleanup: 1, writerOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["RequiredDirect", "RequiredRelay", "OptionalDirect", "OptionalRelay"], checks);
    }

    [Fact]
    public async Task InlineSelectionPropagatesTheResultAfterItsWriterReleases()
    {
        const string path = "inline-selected-writer-result.ds";
        const string reader = """

            resource BatchReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<List<int>, string> {
                    let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                    Success(items)
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openBatchReader(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            """;
        const string first = """
            let firstOutcome = using reader = openBatchReader(1, 0) { await reader.read(2, 3) }
            let firstItems = firstOutcome?
            for item in firstItems { (using writer = openWriter(1, 0) { await writer.put(item, 0) })? }
            """;
        const string second = "using reader = openBatchReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string named = "let outcome = " + second + "\nlet items = outcome?";
        const string inline = "let items = (" + second + ")?";
        const string low = "using writer = openWriter(if item <= 3 { message.writerOpen } else { 0 }, message.writerCleanup)" +
            " { " + Write + " }";
        const string high = "using writer = openWriter(if item > 3 { message.writerOpen } else { 0 }, message.writerCleanup)" +
            " { " + Write + " }";
        var conditional = "if item <= 3 { " + low + " } else { " + high + " }";
        var matched = $$"""
            match item {
                small when small <= 3 => {{low.Replace("item", "small", StringComparison.Ordinal)}}
                _ => {{high}}
            }
            """;

        static string Caller(string name, string read, string action, string invoke, bool optional = false,
            string source = "items")
        {
            var batch = read + "\n" + Batch(action, source);
            if (optional) batch = "if message.first == 4 { () } else {\n" + batch + "\n}";
            return $$"""

                actor {{name}} { Handle(message: Request): Result<int, string> {
                    {{first}}
                    {{batch}}
                    {{invoke}}
                } }
                """;
        }

        var module = Module + Relay + reader;
        var controls = DSharpCompiler.Compile(module +
            Caller("DirectControl", named, "let written = " + conditional + "\nwritten?", Invoke) +
            Caller("RelayControl", inline, "let written = " + matched + "\nwritten?", RelayInvoke, optional: true), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the named selected writer controls: {string.Join("; ", controls.Diagnostics)}");

        var choose = "(" + conditional + ")?";
        var select = "(" + matched + ")?";
        var compiled = DSharpCompiler.Compile(module + Caller("RequiredDirect", named, choose, Invoke) +
            Caller("RequiredRelay", inline, select, RelayInvoke) +
            Caller("OptionalDirect", inline, choose, Invoke, optional: true) +
            Caller("OptionalRelay", named, select, RelayInvoke, optional: true), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected inline propagation of the released writer result: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", named, choose.Replace("if item <= 3", "if identity(item) <= 3", StringComparison.Ordinal), Invoke),
            Caller("Bad", named, choose.Replace(high, "unrelated(item)", StringComparison.Ordinal), Invoke),
            Caller("Bad", inline, select.Replace("when small <= 3", "when identity(small) <= 3", StringComparison.Ordinal), RelayInvoke),
            Caller("Bad", inline, select.Replace("writer.put(small,", "writer.put((" + Invoke + ")?,", StringComparison.Ordinal),
                RelayInvoke),
            Caller("Bad", named + "\nlet copied = items", select, RelayInvoke, source: "copied"),
            Caller("Bad", named.Replace("= outcome?", "= alias?", StringComparison.Ordinal)
                .Replace("let items", "let alias = outcome\nlet items", StringComparison.Ordinal), choose, Invoke),
            Caller("Bad", named, select, "await relay(2, message with { first = 0 })", optional: true)
        ];
        AssertOwnershipErrors(module, path, rejected);
        const string checks = """
            await Refuse(handle, Request(first: 5, second: 0, decline: 5));
            await Reject<OverflowException>(handle, Request(first: 5, second: 0, decline: 5, writerCleanup: 1));
            if (name == names[2] || name == names[3])
                await Accept(handle, Request(first: 4, readOpen: 0, readCleanup: 1, writerOpen: 0, writerCleanup: 1));
            """;
        await AssertGeneratedExecution(compiled, path, ["RequiredDirect", "RequiredRelay", "OptionalDirect", "OptionalRelay"], checks);
    }

    [Fact]
    public async Task InlineSelectionReleasesBeforeTheNextWriterAcquires()
    {
        const string path = "sequential-selected-writer-result.ds";
        const string reader = """

            resource BatchReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<List<int>, string> {
                    let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                    Success(items)
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openBatchReader(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            """;
        const string first = """
            let firstOutcome = using reader = openBatchReader(1, 0) { await reader.read(2, 3) }
            let firstItems = firstOutcome?
            for item in firstItems { (using writer = openWriter(1, 0) { await writer.put(item, 0) })? }
            """;
        const string second = "using reader = openBatchReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string named = "let outcome = " + second + "\nlet items = outcome?";
        const string inline = "let items = (" + second + ")?";
        const string low = "using writer = openWriter(if item <= 3 { message.writerOpen } else { 0 }, message.writerCleanup)" +
            " { " + Write + " }";
        const string high = "using writer = openWriter(if item > 3 { message.writerOpen } else { 0 }, message.writerCleanup)" +
            " { " + Write + " }";
        const string finish = """
            (using writer = openWriter(if message.second == 66 { 0 } else { 1 }, 0) {
                await writer.put(item, if message.second == 68 { item } else { 0 })
            })?
            """;
        var conditional = "if item <= 3 { " + low + " } else { " + high + " }";
        var matched = $$"""
            match item {
                small when small <= 3 => {{low.Replace("item", "small", StringComparison.Ordinal)}}
                _ => {{high}}
            }
            """;

        static string Caller(string name, string read, string action, string invoke, bool optional = false,
            string source = "items", string last = finish)
        {
            var batch = read + "\n" + Batch(action + "\n" + last, source);
            if (optional) batch = "if message.first == 4 { () } else {\n" + batch + "\n}";
            return $$"""

                actor {{name}} { Handle(message: Request): Result<int, string> {
                    {{first}}
                    {{batch}}
                    {{invoke}}
                } }
                """;
        }

        var module = Module + Relay + reader;
        var controls = DSharpCompiler.Compile(module +
            Caller("DirectControl", named, "let written = " + conditional + "\nwritten?", Invoke) +
            Caller("RelayControl", inline, "let written = " + matched + "\nwritten?", RelayInvoke, optional: true), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the named writer sequence controls: {string.Join("; ", controls.Diagnostics)}");

        var choose = "(" + conditional + ")?";
        var select = "(" + matched + ")?";
        var compiled = DSharpCompiler.Compile(module + Caller("RequiredDirect", named, choose, Invoke) +
            Caller("RequiredRelay", inline, select, RelayInvoke) +
            Caller("OptionalDirect", inline, choose, Invoke, optional: true) +
            Caller("OptionalRelay", named, select, RelayInvoke, optional: true), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected inline released writer propagation before a separate writer: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", named, choose.Replace("if item <= 3", "if identity(item) <= 3", StringComparison.Ordinal), Invoke),
            Caller("Bad", named, choose.Replace(high, "unrelated(item)", StringComparison.Ordinal), Invoke),
            Caller("Bad", inline, select.Replace("when small <= 3", "when identity(small) <= 3", StringComparison.Ordinal), RelayInvoke),
            Caller("Bad", inline, select.Replace("writer.put(small,", "writer.put((" + Invoke + ")?,", StringComparison.Ordinal),
                RelayInvoke),
            Caller("Bad", named + "\nlet copied = items", select, RelayInvoke, source: "copied"),
            Caller("Bad", named, select, Invoke, source: "[message.first, message.second]"),
            Caller("Bad", named, "let written = " + conditional + "\nlet alias = written\nalias?", Invoke),
            Caller("Bad", named, select, "await relay(2, message with { first = 0 })", optional: true),
            Caller("Bad", named, choose, Invoke, last: "()")
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            await Refuse(handle, Request(second: 66, decline: 3));
            await Refuse(handle, Request(first: 5, second: 66, decline: 5));
            await Reject<OverflowException>(handle, Request(first: 5, second: 66, decline: 5, writerCleanup: 1));
            await Reject<DivideByZeroException>(handle, Request(second: 66));
            await Refuse(handle, Request(second: 68));
            if (name == names[2] || name == names[3])
                await Accept(handle, Request(first: 4, second: 66, readOpen: 0, readCleanup: 1, writerOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["RequiredDirect", "RequiredRelay", "OptionalDirect", "OptionalRelay"], checks);
    }

    [Fact]
    public async Task InlineWriterReleasesBeforeTheNextWriterAcquires()
    {
        const string path = "inline-sequential-writers.ds";
        const string reader = """

            resource BatchReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<List<int>, string> {
                    let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                    Success(items)
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openBatchReader(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            """;
        const string first = """
            let firstOutcome = using reader = openBatchReader(1, 0) { await reader.read(2, 3) }
            let firstItems = firstOutcome?
            for item in firstItems { (using writer = openWriter(1, 0) { await writer.put(item, 0) })? }
            """;
        const string second = "using reader = openBatchReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string named = "let outcome = " + second + "\nlet items = outcome?";
        const string inline = "let items = (" + second + ")?";
        const string finish = """
            (using writer = openWriter(if message.second == 66 { 0 } else { 1 },
                if message.second == 69 { 1 } else { 0 }) {
                await writer.put(item, if message.second == 68 { item } else { 0 })
            })?
            """;

        static string Caller(string name, string read, string action, string invoke, bool optional = false,
            string source = "items", string last = finish)
        {
            var batch = read + "\n" + Batch(action + "\n" + last, source);
            if (optional) batch = "if message.first == 4 { () } else {\n" + batch + "\n}";
            return $$"""

                actor {{name}} { Handle(message: Request): Result<int, string> {
                    {{first}}
                    {{batch}}
                    {{invoke}}
                } }
                """;
        }

        var module = Module + Relay + reader;
        var controls = DSharpCompiler.Compile(module +
            Caller("DirectControl", named, Named, Invoke) +
            Caller("RelayControl", inline, Named, RelayInvoke, optional: true), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the named first writer controls: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(module + Caller("RequiredDirect", named, Outside, Invoke) +
            Caller("RequiredRelay", inline, Outside, RelayInvoke) +
            Caller("OptionalDirect", inline, Outside, Invoke, optional: true) +
            Caller("OptionalRelay", named, Outside, RelayInvoke, optional: true), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected inline first writer propagation before the next writer: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", named, Outside.Replace("openWriter(message.writerOpen", "openWriter(identity(item)",
                StringComparison.Ordinal), Invoke),
            Caller("Bad", inline, Outside.Replace("writer.put(item,", "writer.put((" + Invoke + ")?,",
                StringComparison.Ordinal), RelayInvoke),
            Caller("Bad", named, "unrelated(item)?", Invoke),
            Caller("Bad", named, Named.Replace("written?", "let alias = written\nalias?", StringComparison.Ordinal), Invoke),
            Caller("Bad", named.Replace("let items", "let alias = outcome\nlet items", StringComparison.Ordinal)
                .Replace("= outcome?", "= alias?", StringComparison.Ordinal), Outside, Invoke),
            Caller("Bad", inline + "\nlet copied = items", Outside, RelayInvoke, source: "copied"),
            Caller("Bad", named, Outside, "await relay(2, message with { first = 0 })", optional: true),
            Caller("Bad", named, Outside, Invoke, last: "()")
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            await Refuse(handle, Request(second: 66, decline: 3));
            await Refuse(handle, Request(first: 5, second: 66, decline: 5));
            await Reject<OverflowException>(handle, Request(first: 5, second: 66, decline: 5, writerCleanup: 1));
            await Reject<DivideByZeroException>(handle, Request(second: 66));
            await Refuse(handle, Request(second: 68));
            await Reject<OverflowException>(handle, Request(second: 69));
            if (name == names[2] || name == names[3])
                await Accept(handle, Request(first: 4, second: 66, readOpen: 0, readCleanup: 1, writerOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["RequiredDirect", "RequiredRelay", "OptionalDirect", "OptionalRelay"], checks);
    }

    [Fact]
    public async Task InlineSelectedValidationSuppliesTheWriterAfterRelease()
    {
        const string path = "inline-selected-validation.ds";
        const string resources = """

            resource BatchReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<List<int>, string> {
                    let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                    Success(items)
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            resource Validator(seed: int, cleanup: int) {
                async validate(item: int, decline: int): Result<int, string> {
                    let valid = seed / await later(item)
                    if item == decline { Error("writer declined") } else { Success(if item <= 3 { 11 } else { 17 }) }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openBatchReader(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            fn openValidator(divisor: int, cleanup: int): Validator { Validator(84 / divisor, cleanup) }
            fn fabricatedValidation(item: int): Result<int, string> { Success(item) }
            """;
        const string first = """
            let firstOutcome = using reader = openBatchReader(1, 0) { await reader.read(2, 3) }
            let firstItems = firstOutcome?
            for item in firstItems { (using writer = openWriter(1, 0) { await writer.put(item, 0) })? }
            """;
        const string second = "using reader = openBatchReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string named = "let outcome = " + second + "\nlet items = outcome?";
        const string inline = "let items = (" + second + ")?";
        const string low = "using check = openValidator(if item <= 3 { message.writerOpen } else { 0 }, message.writerCleanup)" +
            " { await check.validate(item, message.decline) }";
        const string high = "using check = openValidator(if item > 3 { message.writerOpen } else { 0 }, message.writerCleanup)" +
            " { await check.validate(item, message.decline) }";
        const string finish = """
            (using writer = openWriter(if message.second == 66 { 0 } else { 1 }, 0) {
                await writer.put(checkedItem, if message.second == 68 { 11 } else { 0 })
            })?
            """;
        var conditional = "if item <= 3 { " + low + " } else { " + high + " }";
        var matched = $$"""
            match item {
                small when small <= 3 => {{low.Replace("item", "small", StringComparison.Ordinal)}}
                _ => {{high}}
            }
            """;

        static string Caller(string name, string read, string binding, string invoke, bool optional = false,
            string source = "items", string last = finish)
        {
            var batch = read + "\n" + Batch(binding + "\n" + last, source);
            if (optional) batch = "if message.first == 4 { () } else {\n" + batch + "\n}";
            return $$"""

                actor {{name}} { Handle(message: Request): Result<int, string> {
                    {{first}}
                    {{batch}}
                    {{invoke}}
                } }
                """;
        }

        var module = Module + Relay + resources;
        var control = DSharpCompiler.Compile(module +
            Caller("DirectControl", named, "let validated = " + conditional + "\nlet checkedItem = validated?", Invoke) +
            Caller("RelayControl", inline, "let validated = " + matched + "\nlet checkedItem = validated?",
                RelayInvoke, optional: true), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0,
            $"Expected the named validation controls: {string.Join("; ", control.Diagnostics)}");

        var choose = "let checkedItem = (" + conditional + ")?";
        var select = "let checkedItem = (" + matched + ")?";
        var compiled = DSharpCompiler.Compile(module + Caller("RequiredDirect", named, choose, Invoke) +
            Caller("RequiredRelay", inline, select, RelayInvoke) +
            Caller("OptionalDirect", inline, choose, Invoke, optional: true) +
            Caller("OptionalRelay", named, select, RelayInvoke, optional: true), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected the inline validated data binding: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", named, choose.Replace("(if item <= 3", "(if identity(item) <= 3", StringComparison.Ordinal), Invoke),
            Caller("Bad", inline, select.Replace("when small <= 3", "when identity(small) <= 3", StringComparison.Ordinal), RelayInvoke),
            Caller("Bad", named, choose.Replace(high, "fabricatedValidation(item)", StringComparison.Ordinal), Invoke),
            Caller("Bad", named, choose.Replace("check.validate(item,", "check.validate((" + Invoke + ")?,", StringComparison.Ordinal), Invoke),
            Caller("Bad", named + "\nlet copied = items", select, RelayInvoke, source: "copied"),
            Caller("Bad", named, "let validated = " + conditional + "\nlet copy = validated\nlet checkedItem = copy?", Invoke),
            Caller("Bad", named, select, Invoke, source: "[message.first, message.second]"),
            Caller("Bad", named, select, "await relay(2, message with { first = 0 })", optional: true),
            Caller("Bad", named, choose, Invoke, last: "()")
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            await Refuse(handle, Request(second: 66, decline: 3));
            await Refuse(handle, Request(first: 5, second: 66, decline: 5));
            await Reject<OverflowException>(handle, Request(first: 5, second: 66, decline: 5, writerCleanup: 1));
            await Reject<DivideByZeroException>(handle, Request(second: 66));
            await Refuse(handle, Request(second: 68));
            await Accept(handle, Request(first: 6, second: 68));
            if (name == names[2] || name == names[3])
                await Accept(handle, Request(first: 4, second: 66, readOpen: 0, readCleanup: 1, writerOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["RequiredDirect", "RequiredRelay", "OptionalDirect", "OptionalRelay"], checks);
    }

    [Fact]
    public async Task InlineSelectedReaderSuppliesTheBatchAfterRelease()
    {
        const string path = "inline-selected-batch-reader.ds";
        const string reader = """

            resource SelectedReader(seed: int, cleanup: int) {
                async read(first: int, second: int, refusal: string): Result<List<int>, string> {
                    if seed < 0 { Error(refusal) }
                    else { if seed > 0 { Success([await later(first), second]) } else { Success([]) } }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openSelectedReader(divisor: int, cleanup: int): SelectedReader { SelectedReader(84 / divisor, cleanup) }
            fn readerDeclined(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            fn fabricatedReader(): Result<List<int>, string> { Success([1]) }
            """;
        const string first = """
            let firstOutcome = using reader = openSelectedReader(1, 0) { await reader.read(2, 3, "first reader declined") }
            let firstItems = firstOutcome?
            for item in firstItems { (using writer = openWriter(1, 0) { await writer.put(item, 0) })? }
            """;
        const string primary = "using reader = openSelectedReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second, \"primary reader declined\") }";
        const string archive = "using reader = openSelectedReader(message.first, message.readCleanup)" +
            " { await reader.read(message.second, message.first, \"archive reader declined\") }";
        var conditional = "if message.decline == 99 { " + archive + " } else { " + primary + " }";
        var matched = $$"""
            match message.decline {
                choice when choice == 99 => {{archive}}
                _ => {{primary}}
            }
            """;

        static string NamedRead(string selection) => "let outcome = " + selection + "\nlet items = outcome?";
        static string InlineRead(string selection) => "let items = (" + selection + ")?";
        static string Caller(string name, string read, string invoke, bool optional = false,
            string source = "items", string writer = Outside)
        {
            var batch = read + "\n" + Batch(writer, source);
            if (optional) batch = "if message.first == 4 { () } else {\n" + batch + "\n}";
            return $$"""

                actor {{name}} { Handle(message: Request): Result<int, string> {
                    {{first}}
                    {{batch}}
                    {{invoke}}
                } }
                """;
        }

        var module = Module + Relay + reader;
        var controls = DSharpCompiler.Compile(module +
            Caller("DirectControl", NamedRead(conditional), Invoke) +
            Caller("RelayControl", NamedRead(matched), RelayInvoke, optional: true), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the named selected reader controls: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(module +
            Caller("RequiredDirect", InlineRead(conditional), Invoke) +
            Caller("RequiredRelay", InlineRead(matched), RelayInvoke) +
            Caller("OptionalDirect", InlineRead(conditional), Invoke, optional: true) +
            Caller("OptionalRelay", InlineRead(matched), RelayInvoke, optional: true), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected inline propagation from the released selected reader: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", InlineRead(conditional.Replace("if message.decline", "if identity(message.decline)",
                StringComparison.Ordinal)), Invoke),
            Caller("Bad", InlineRead(matched.Replace("when choice == 99", "when identity(choice) == 99",
                StringComparison.Ordinal)), RelayInvoke),
            Caller("Bad", InlineRead(matched.Replace(archive, "fabricatedReader()", StringComparison.Ordinal)), Invoke),
            Caller("Bad", InlineRead(conditional.Replace("await reader.read(message.second,",
                "await reader.read((" + Invoke + ")?,", StringComparison.Ordinal)), Invoke),
            Caller("Bad", NamedRead(conditional).Replace("let items = outcome?", "let copy = outcome\nlet items = copy?",
                StringComparison.Ordinal), Invoke),
            Caller("Bad", InlineRead(matched) + "\nlet copy = items", RelayInvoke, source: "copy"),
            Caller("Bad", InlineRead(matched), "await relay(2, message with { first = 0 })", optional: true),
            Caller("Bad", InlineRead(conditional), Invoke, writer: "()")
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            await Accept(handle, Request(readOpen: 0, decline: 99));
            await Accept(handle, Request(first: 0, readOpen: 99, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 0, decline: 99, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(readOpen: 0, decline: 99, readCleanup: 1, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -1, readOpen: 0, decline: 99, readCleanup: 1, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(readOpen: -1, readCleanup: 1, writerOpen: 0));
            foreach (var (request, expected) in new[] {
                (Request(readOpen: -1, writerOpen: 0), "primary reader declined"),
                (Request(first: -1, readOpen: 0, decline: 99, writerOpen: 0), "archive reader declined") })
            {
                var dispatcher = new Dispatcher(request);
                var task = Start(handle, request, dispatcher);
                await task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("readerDeclined", Result(task), expected),
                    "the selected reader refusal must skip the second batch writers and Invoke");
            }
            if (name == names[2] || name == names[3])
                await Accept(handle, Request(first: 4, decline: 99, readOpen: 0, readCleanup: 1, writerOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["RequiredDirect", "RequiredRelay", "OptionalDirect", "OptionalRelay"], checks);
    }

    [Fact]
    public async Task SingleInlineSelectedReaderSuppliesDirectInvokeAfterRelease()
    {
        const string path = "single-inline-selected-reader.ds";
        const string reader = """

            resource SelectedReader(seed: int, cleanup: int) {
                async read(first: int, second: int, refusal: string): Result<List<int>, string> {
                    if seed < 0 { Error(refusal) }
                    else { if seed > 0 { Success([await later(first), second]) } else { Success([]) } }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openSelectedReader(divisor: int, cleanup: int): SelectedReader { SelectedReader(84 / divisor, cleanup) }
            fn readerDeclined(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            fn fabricatedReader(): Result<List<int>, string> { Success([1]) }
            """;
        const string primary = "using reader = openSelectedReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second, \"primary reader declined\") }";
        const string archive = "using reader = openSelectedReader(message.first, message.readCleanup)" +
            " { await reader.read(message.second, message.first, \"archive reader declined\") }";
        var conditional = "if message.decline == 99 { " + archive + " } else { " + primary + " }";
        var matched = $$"""
            match message.decline {
                choice when choice == 99 => {{archive}}
                _ => {{primary}}
            }
            """;

        static string NamedRead(string selection) => "let outcome = " + selection + "\nlet items = outcome?";
        static string InlineRead(string selection) => "let items = (" + selection + ")?";
        static string Caller(string name, string read, string invoke = Invoke, string source = "items", string writer = Outside) => $$"""

            actor {{name}} { Handle(message: Request): Result<int, string> {
                {{read}}
                {{Batch(writer, source)}}
                {{invoke}}
            } }
            """;

        var module = Module + Relay + reader;
        var controls = DSharpCompiler.Compile(module +
            Caller("NamedConditional", NamedRead(conditional)) + Caller("NamedMatch", NamedRead(matched)) +
            Caller("RelayedConditional", InlineRead(conditional), RelayInvoke) +
            Caller("RelayedMatch", InlineRead(matched), RelayInvoke) + Caller("OrdinaryInline", InlineRead(primary)), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the named direct and inline relay controls: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(module +
            Caller("DirectConditional", InlineRead(conditional)) + Caller("DirectMatch", InlineRead(matched)), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected one completed inline selected reader batch before direct Invoke: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", InlineRead(conditional.Replace("if message.decline", "if identity(message.decline)", StringComparison.Ordinal))),
            Caller("Bad", InlineRead(matched.Replace("when choice == 99", "when identity(choice) == 99", StringComparison.Ordinal))),
            Caller("Bad", InlineRead(matched.Replace(archive, "fabricatedReader()", StringComparison.Ordinal))),
            Caller("Bad", InlineRead(conditional.Replace("await reader.read(message.second,",
                "await reader.read((" + Invoke + ")?,", StringComparison.Ordinal))),
            Caller("Bad", NamedRead(conditional).Replace("let items = outcome?", "let copy = outcome\nlet items = copy?",
                StringComparison.Ordinal)),
            Caller("Bad", InlineRead(matched) + "\nlet copy = items", source: "copy"),
            Caller("Bad", InlineRead(conditional), source: "[message.first, message.second]"),
            Caller("Bad", InlineRead(conditional), writer: "()")
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            await Accept(handle, Request(readOpen: 0, decline: 99));
            await Accept(handle, Request(first: 0, readOpen: 99, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 0, decline: 99, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(first: -1, readOpen: 0, decline: 99, readCleanup: 1, writerOpen: 0));
            foreach (var (request, expected) in new[] {
                (Request(readOpen: -1, writerOpen: 0), "primary reader declined"),
                (Request(first: -1, readOpen: 0, decline: 99, writerOpen: 0), "archive reader declined") })
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("readerDeclined", Result(pending), expected),
                    "the selected reader refusal must skip its writers and Invoke");
            }
            """;
        await AssertGeneratedExecution(compiled, path, ["DirectConditional", "DirectMatch"], checks);
    }

    [Fact]
    public async Task HelperPropagatesOneInlineSelectedReaderBeforeItsWriterBatch()
    {
        const string path = "helper-inline-selected-reader.ds";
        const string reader = """

            resource BatchReader(seed: int, cleanup: int) {
                async read(first: int, second: int, refusal: string): Result<List<int>, string> {
                    if seed < 0 { Error(refusal) }
                    else { if seed > 0 { Success([await later(first), second]) } else { Success([]) } }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openBatchReader(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            fn readerDeclined(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            fn inventedReader(): Result<List<int>, string> { Success([1]) }
            """;
        const string primary = "using reader = openBatchReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second, \"primary reader refused\") }";
        const string alternate = "using reader = openBatchReader(message.first, message.readCleanup)" +
            " { await reader.read(message.second, message.first, \"alternate reader refused\") }";
        var conditional = "if message.decline == 99 { " + alternate + " } else { " + primary + " }";
        var matched = $$"""
            match message.decline {
                choice when choice == 99 => {{alternate}}
                _ => {{primary}}
            }
            """;
        static string Inline(string selection) => "let items = (" + selection + ")?";
        static string NamedRead(string selection) => "let outcome = " + selection + "\nlet items = outcome?";

        var module = Module + reader;
        var controls = DSharpCompiler.Compile(module + Helper("OrdinaryInline", read: Inline(primary)) +
            Helper("NamedConditional", read: NamedRead(conditional)) + Helper("NamedMatch", read: NamedRead(matched)), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0 && controls.RequiresRuntime,
            $"Expected the fixed inline and named selection controls: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(module + Helper("ConditionalHelper", read: Inline(conditional)) +
            Helper("MatchHelper", read: Inline(matched)), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected one selected inline batch in the awaited helper: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Helper("Bad", read: Inline(conditional.Replace("if message.decline", "if identity(message.decline)", StringComparison.Ordinal))),
            Helper("Bad", read: Inline(matched.Replace("when choice == 99", "when identity(choice) == 99", StringComparison.Ordinal))),
            Helper("Bad", read: Inline(matched.Replace(alternate, "inventedReader()", StringComparison.Ordinal))),
            Helper("Bad", read: Inline(conditional.Replace("reader.read(message.second,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal))),
            Helper("Bad", read: NamedRead(conditional).Replace("let items = outcome?", "let alias = outcome\nlet items = alias?",
                StringComparison.Ordinal)),
            Helper("Bad", read: Inline(matched) + "\nlet alias = items", source: "alias"),
            Helper("Bad", read: Inline(conditional), source: "[message.first]"),
            Helper("Bad", read: Inline(conditional), writer: "()"),
            Helper("Bad", read: Inline(matched), result: "await Invoke<Worker>(message with { first = 0 })"),
            Helper("Bad", read: Inline(conditional)).Replace("await finish(2, message)",
                "await finish(2, message with { first = 0 })", StringComparison.Ordinal),
            Helper("Bad", read: Inline(matched)).Replace("await finish(2, message)",
                "await finish(identity(2), message)", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            await Accept(handle, Request());
            await Accept(handle, Request(readOpen: 0, decline: 99));
            await Accept(handle, Request(first: 0, readOpen: 99, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 0, decline: 99, readCleanup: 1));
            await Reject<DivideByZeroException>(handle, Request(second: 0, readOpen: 0, decline: 99));
            await Reject<OverflowException>(handle, Request(first: -1, readOpen: 0, decline: 99, readCleanup: 1, writerOpen: 0));

            foreach (var (request, expected) in new[] {
                (Request(readOpen: -1, writerOpen: 0), "primary reader refused"),
                (Request(first: -1, readOpen: 0, decline: 99, writerOpen: 0), "alternate reader refused") })
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("readerDeclined", Result(pending), expected),
                    "the released reader refusal must skip all writes and Invoke");
            }
            """;
        await AssertGeneratedExecution(compiled, path, ["ConditionalHelper", "MatchHelper"], checks);
    }

    [Fact]
    public async Task HelperInlineSelectionFeedsTheSecondWriterBatch()
    {
        const string path = "helper-inline-selected-second-reader.ds";
        const string reader = """

            resource BatchReader(seed: int, cleanup: int) {
                async read(first: int, second: int, refusal: string): Result<List<int>, string> {
                    if seed < 0 { Error(refusal) }
                    else { if seed > 0 { Success([await later(first), second]) } else { Success([]) } }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openBatchReader(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            fn readerDeclined(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            fn fabricatedReader(): Result<List<int>, string> { Success([1]) }
            """;
        const string first = """
            let firstOutcome = using reader = openBatchReader(if marker == 2 { 1 } else { 0 }, 0) { await reader.read(2, 3, "first reader refused") }
            let firstItems = firstOutcome?
            for item in firstItems {
                (using writer = openWriter(if message.second == 73 { 0 } else { 1 }, 0) { await writer.put(item, 0) })?
            }
            """;
        const string primary = "using reader = openBatchReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second, \"primary reader refused\") }";
        const string alternate = "using reader = openBatchReader(message.first, message.readCleanup)" +
            " { await reader.read(message.second, message.first, \"alternate reader refused\") }";
        var conditional = "if message.decline == 99 { " + alternate + " } else { " + primary + " }";
        var matched = $$"""
            match message.decline {
                choice when choice == 99 => {{alternate}}
                _ => {{primary}}
            }
            """;
        static string InlineRead(string selection) => "let items = (" + selection + ")?";
        static string NamedRead(string selection) => "let outcome = " + selection + "\nlet items = outcome?";
        static string Caller(string name, string read, bool optional = false, string source = "items", string writer = Outside)
        {
            var second = read + "\n" + Batch(writer, source);
            if (optional) second = "if message.first == 4 { () } else {\n" + second + "\n}";
            return $$"""

                actor {{name}} {
                    async finish(marker: int, message: Request): Result<int, string> {
                        {{first}}
                        {{second}}
                        {{Invoke}}
                    }
                    Handle(message: Request): Result<int, string> { await finish(2, message) }
                }
                """;
        }

        var module = Module + reader;
        var controls = DSharpCompiler.Compile(module + Caller("RequiredNamed", NamedRead(conditional)) +
            Caller("OptionalNamed", NamedRead(matched), optional: true), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected named second reader controls: {string.Join("; ", controls.Diagnostics)}");

        var choose = InlineRead(conditional);
        var select = InlineRead(matched);
        var compiled = DSharpCompiler.Compile(module + Caller("RequiredConditional", choose) +
            Caller("RequiredMatch", select) + Caller("OptionalConditional", choose, optional: true) +
            Caller("OptionalMatch", select, optional: true), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected inline second reader propagation in the awaited helper: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", choose.Replace("if message.decline", "if identity(message.decline)", StringComparison.Ordinal)),
            Caller("Bad", select.Replace("when choice == 99", "when identity(choice) == 99", StringComparison.Ordinal)),
            Caller("Bad", select.Replace(alternate, "fabricatedReader()", StringComparison.Ordinal)),
            Caller("Bad", choose.Replace("reader.read(message.second,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Caller("Bad", NamedRead(conditional).Replace("let items = outcome?", "let copy = outcome\nlet items = copy?",
                StringComparison.Ordinal)),
            Caller("Bad", select + "\nlet copied = items", optional: true, source: "copied"),
            Caller("Bad", choose, source: "firstItems"),
            Caller("Bad", choose, writer: "()"),
            Caller("Bad", select, optional: true).Replace(Invoke, "await Invoke<Worker>(message with { first = 0 })",
                StringComparison.Ordinal),
            Caller("Bad", choose).Replace("await finish(2, message)", "await finish(identity(2), message)", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            await Accept(handle, Request(readOpen: 0, decline: 99));
            await Accept(handle, Request(first: 0, readOpen: 99, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 0, decline: 99, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(readOpen: 0, decline: 99, readCleanup: 1, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -1, readOpen: 0, decline: 99, readCleanup: 1, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(readOpen: -1, readCleanup: 1, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 4, second: 73, readCleanup: 1));
            foreach (var (request, expected) in new[] {
                (Request(readOpen: -1, writerOpen: 0), "primary reader refused"),
                (Request(first: -1, readOpen: 0, decline: 99, writerOpen: 0), "alternate reader refused") })
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("readerDeclined", Result(pending), expected),
                    "the released second reader refusal must skip its writers and Invoke");
            }
            if (name == names[2] || name == names[3])
                await Accept(handle, Request(first: 4, decline: 99, readOpen: 0, readCleanup: 1, writerOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["RequiredConditional", "RequiredMatch", "OptionalConditional", "OptionalMatch"], checks);
    }

    [Fact]
    public async Task HelperContinuesAfterAnInlineSelectedFirstReaderBatch()
    {
        const string path = "helper-inline-selected-first-reader.ds";
        const string reader = """

            type FirstPage { items: List<int>
                blocked: bool }
            resource FirstReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<FirstPage, string> {
                    if seed < 0 { Error("first reader refused") }
                    else {
                        Success(FirstPage { items = [await later(first), second]
                            blocked = seed == 21 })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openFirstReader(divisor: int, cleanup: int): FirstReader { FirstReader(84 / divisor, cleanup) }
            fn inventedPage(): Result<FirstPage, string> {
                Success(FirstPage { items = [1]
                    blocked = false })
            }
            fn firstDeclined(result: Result<int, string>): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == "first reader refused"
                }
            }
            """;
        const string primary = "using reader = openFirstReader(if message.second == 71 || message.second == 72 { message.first } else { if message.second == 79 { 4 } else { if marker == 2 { 1 } else { 0 } } }, if message.second == 72 { 1 } else { 0 })" +
            " { await reader.read(2, 3) }";
        const string alternate = "using reader = openFirstReader(if message.first == 74 { 0 } else { 2 }, 0)" +
            " { await reader.read(3, 2) }";
        var conditional = "if message.second == 73 { " + alternate + " } else { " + primary + " }";
        var matched = $$"""
            match message.second {
                value when value == 73 => {{alternate}}
                _ => {{primary}}
            }
            """;
        const string firstWriter = "(using writer = openWriter(if message.second == 76 { 0 } else { 1 }, if message.second == 77 { 1 } else { 0 })" +
            " { await writer.put(item, if message.second == 78 { item } else { 0 }) })?";
        static string Inline(string selection) => "let firstPage = (" + selection + ")?";
        static string NamedRead(string selection) => "let firstOutcome = " + selection + "\nlet firstPage = firstOutcome?";
        static string Caller(string name, string first, bool optional = false, string firstSource = "firstPage.items", string secondSource = "items")
        {
            var nextRead = Read.Replace("message.readOpen", "if firstPage.blocked { 0 } else { message.readOpen }", StringComparison.Ordinal);
            var second = nextRead + "\n" + Batch(Outside, secondSource);
            if (optional) second = "if message.first == 80 { () } else {\n" + second + "\n}";
            return $$"""

                actor {{name}} {
                    async finish(marker: int, message: Request): Result<int, string> {
                        {{first}}
                        {{Batch(firstWriter, firstSource)}}
                        {{second}}
                        {{Invoke}}
                    }
                    Handle(message: Request): Result<int, string> { await finish(2, message) }
                }
                """;
        }

        var module = Module + reader;
        var controls = DSharpCompiler.Compile(module + Caller("RequiredNamed", NamedRead(conditional)) +
            Caller("OptionalNamed", NamedRead(matched), optional: true), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the named first reader controls: {string.Join("; ", controls.Diagnostics)}");

        var choose = Inline(conditional);
        var select = Inline(matched);
        var compiled = DSharpCompiler.Compile(module + Caller("RequiredConditional", choose) + Caller("RequiredMatch", select) +
            Caller("OptionalConditional", choose, optional: true) + Caller("OptionalMatch", select, optional: true), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected a checked second stage after the inline selected first batch: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", choose.Replace("if message.second == 73", "if identity(message.second) == 73", StringComparison.Ordinal)),
            Caller("Bad", select.Replace("when value == 73", "when identity(value) == 73", StringComparison.Ordinal)),
            Caller("Bad", select.Replace(alternate, "inventedPage()", StringComparison.Ordinal)),
            Caller("Bad", choose.Replace("reader.read(3, 2)", "reader.read((" + Invoke + ")?, 2)", StringComparison.Ordinal)),
            Caller("Bad", choose + "\nlet copied = firstPage.items", firstSource: "copied"),
            Caller("Bad", select, optional: true, secondSource: "firstPage.items"),
            Caller("Bad", choose).Replace(Invoke, "await Invoke<Worker>(message with { first = 0 })", StringComparison.Ordinal),
            Caller("Bad", select).Replace("await finish(2, message)", "await finish(identity(2), message)", StringComparison.Ordinal),
            Caller("Bad", choose).Replace("await finish(2, message)", "await finish(2, message with { first = 0 })", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            await Accept(handle, Request(second: 73));
            await Reject<DivideByZeroException>(handle, Request(first: 74, second: 73, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(first: -1, second: 72, readOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(second: 76, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(second: 77, readOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(second: 79, readCleanup: 1));
            await Refuse(handle, Request(second: 78, readOpen: 0));

            var firstRefusal = Request(first: -1, second: 71, readOpen: 0);
            var dispatcher = new Dispatcher(firstRefusal);
            var pending = Start(handle, firstRefusal, dispatcher);
            await pending.WaitAsync(Timeout);
            Require(dispatcher.Calls == 0 && (bool)Call("firstDeclined", Result(pending)),
                "a released first reader refusal must prevent later acquisition and Invoke");

            if (name == names[2] || name == names[3])
                await Accept(handle, Request(first: 80, second: 79, readOpen: 0, writerOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["RequiredConditional", "RequiredMatch", "OptionalConditional", "OptionalMatch"], checks);
    }

    [Fact]
    public async Task DirectInvokeFollowsTwoInlineSelectedReaderBatches()
    {
        const string path = "direct-two-inline-selected-readers.ds";
        const string reader = """

            resource BatchReader(seed: int, cleanup: int) {
                async read(first: int, second: int, refusal: string): Result<List<int>, string> {
                    if seed < 0 { Error(refusal) }
                    else { if seed > 0 { Success([await later(first), second]) } else { Success([]) } }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openBatchReader(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            fn fabricatedReader(): Result<List<int>, string> { Success([1]) }
            fn readerDeclined(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstPrimary = "using reader = openBatchReader(if message.second == 71 || message.second == 72 { message.first } else { 1 }, if message.second == 72 { 1 } else { 0 })" +
            " { await reader.read(2, 3, \"first reader refused\") }";
        const string firstAlternate = "using reader = openBatchReader(if message.first == 74 { 0 } else { 2 }, 0)" +
            " { await reader.read(3, 2, \"first reader refused\") }";
        const string secondPrimary = "using reader = openBatchReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second, \"primary reader refused\") }";
        const string secondAlternate = "using reader = openBatchReader(message.first, message.readCleanup)" +
            " { await reader.read(message.second, message.first, \"alternate reader refused\") }";
        const string firstWriter = "(using writer = openWriter(if message.second == 76 { 0 } else { 1 }, if message.second == 77 { 1 } else { 0 })" +
            " { await writer.put(item, if message.second == 78 { item } else { 0 }) })?";

        var firstConditional = "if message.second == 73 { " + firstAlternate + " } else { " + firstPrimary + " }";
        var firstMatch = $$"""
            match message.second {
                value when value == 73 => {{firstAlternate}}
                _ => {{firstPrimary}}
            }
            """;
        var secondConditional = "if message.decline == 99 { " + secondAlternate + " } else { " + secondPrimary + " }";
        var secondMatch = $$"""
            match message.decline {
                choice when choice == 99 => {{secondAlternate}}
                _ => {{secondPrimary}}
            }
            """;

        static string InlineRead(string binding, string selection) => "let " + binding + " = (" + selection + ")?";
        static string NamedSecondRead(string selection) => "let outcome = " + selection + "\nlet items = outcome?";
        static string Caller(string name, string first, string second, string firstSource = "firstItems",
            string secondSource = "items", string secondWriter = Outside, string result = Invoke) => $$"""

            actor {{name}} {
                Handle(message: Request): Result<int, string> {
                    {{first}}
                    {{Batch(firstWriter, firstSource)}}
                    {{second}}
                    {{Batch(secondWriter, secondSource)}}
                    {{result}}
                }
            }
            """;

        var module = Module + Relay + reader;
        var chooseFirst = InlineRead("firstItems", firstConditional);
        var matchFirst = InlineRead("firstItems", firstMatch);
        var chooseSecond = InlineRead("items", secondConditional);
        var matchSecond = InlineRead("items", secondMatch);
        var controls = DSharpCompiler.Compile(module + Caller("NamedSecond", chooseFirst, NamedSecondRead(secondMatch)) +
            Caller("OrdinaryRelay", matchFirst, chooseSecond, result: RelayInvoke), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0 && controls.RequiresRuntime,
            $"Expected the named second reader and ordinary relay controls: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(module + Caller("TwoConditionals", chooseFirst, chooseSecond) +
            Caller("ConditionalThenMatch", chooseFirst, matchSecond) + Caller("MatchThenConditional", matchFirst, chooseSecond) +
            Caller("TwoMatches", matchFirst, matchSecond), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected both inline selected reader batches before direct Invoke: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", chooseFirst + "\nlet copied = firstItems", chooseSecond, firstSource: "copied"),
            Caller("Bad", matchFirst, matchSecond + "\nlet copied = items", secondSource: "copied"),
            Caller("Bad", chooseFirst, NamedSecondRead(secondMatch).Replace("let items = outcome?",
                "let copied = outcome\nlet items = copied?", StringComparison.Ordinal)),
            Caller("Bad", chooseFirst, chooseSecond, secondSource: "firstItems"),
            Caller("Bad", matchFirst, matchSecond.Replace(secondAlternate, "fabricatedReader()", StringComparison.Ordinal)),
            Caller("Bad", chooseFirst, chooseSecond.Replace("reader.read(message.second,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Caller("Bad", chooseFirst.Replace("if message.second == 73", "if identity(message.second) == 73",
                StringComparison.Ordinal), chooseSecond),
            Caller("Bad", matchFirst, matchSecond.Replace("when choice == 99", "when identity(choice) == 99", StringComparison.Ordinal)),
            Caller("Bad", chooseFirst, chooseSecond, secondWriter: "()"),
            Caller("Bad", matchFirst, matchSecond, result: "await relay(2, message with { first = 0 })"),
            Caller("Bad", InlineRead("firstItems", firstPrimary), chooseSecond)
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            await Accept(handle, Request(second: 73));
            await Accept(handle, Request(readOpen: 0, decline: 99));
            await Accept(handle, Request(first: 0, readOpen: 99, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 74, second: 73, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(first: -1, second: 72, readOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(second: 76, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(second: 77, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -1, readOpen: 0, decline: 99, readCleanup: 1, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 0, decline: 99, readCleanup: 1));
            await Refuse(handle, Request(second: 78, readOpen: 0));

            foreach (var (request, expected) in new[] {
                (Request(first: -1, second: 71, readOpen: 0), "first reader refused"),
                (Request(readOpen: -1, writerOpen: 0), "primary reader refused"),
                (Request(first: -1, readOpen: 0, decline: 99, writerOpen: 0), "alternate reader refused") })
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("readerDeclined", Result(pending), expected),
                    "a reader refusal must propagate after release and prevent later acquisition and Invoke");
            }
            """;
        await AssertGeneratedExecution(compiled, path,
            ["TwoConditionals", "ConditionalThenMatch", "MatchThenConditional", "TwoMatches"], checks);
    }

    [Fact]
    public async Task DirectInvokeFollowsSelectedFirstAndFixedSecondReaderBatches()
    {
        const string path = "direct-selected-first-fixed-second.ds";
        const string reader = """

            type BatchPage { items: List<int>
                blockNext: bool }
            resource BatchReader(seed: int, cleanup: int) {
                async read(first: int, second: int, refusal: string): Result<BatchPage, string> {
                    if seed < 0 { Error(refusal) }
                    else {
                        let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                        Success(BatchPage { items = items
                            blockNext = seed == 21 })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openBatchReader(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            fn fabricatedPage(): Result<BatchPage, string> {
                Success(BatchPage { items = [1]
                    blockNext = false })
            }
            fn readerDeclined(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstPrimary = """
            using reader = openBatchReader(
                if message.second == 71 || message.second == 72 { message.first }
                else { if message.second == 79 { 4 } else { 1 } },
                if message.second == 72 { 1 } else { 0 }) { await reader.read(2, 3, "first reader refused") }
            """;
        const string firstAlternate = "using reader = openBatchReader(if message.first == 74 { 0 } else { 2 }, 0)" +
            " { await reader.read(3, 2, \"first reader refused\") }";
        const string fixedSecond = "using reader = openBatchReader(if firstPage.blockNext { 0 } else { message.readOpen }, message.readCleanup)" +
            " { await reader.read(message.first, message.second, \"second reader refused\") }";
        const string firstWriter = "(using writer = openWriter(if message.second == 76 { 0 } else { 1 }, if message.second == 77 { 1 } else { 0 })" +
            " { await writer.put(item, if message.second == 78 { item } else { 0 }) })?";
        var conditional = "if message.second == 73 { " + firstAlternate + " } else { " + firstPrimary + " }";
        var matched = $$"""
            match message.second {
                choice when choice == 73 => {{firstAlternate}}
                _ => {{firstPrimary}}
            }
            """;
        static string Inline(string binding, string scope) => "let " + binding + " = (" + scope + ")?";
        const string namedSecond = "let outcome = " + fixedSecond + "\nlet secondPage = outcome?";
        static string Caller(string name, string first, string second, string firstSource = "firstPage.items",
            string secondSource = "secondPage.items", string writer = Outside, string result = Invoke) => $$"""

            actor {{name}} {
                Handle(message: Request): Result<int, string> {
                    {{first}}
                    {{Batch(firstWriter, firstSource)}}
                    {{second}}
                    {{Batch(writer, secondSource)}}
                    {{result}}
                }
            }
            """;

        var module = Module + Relay + reader;
        var choose = Inline("firstPage", conditional);
        var select = Inline("firstPage", matched);
        var fixedInline = Inline("secondPage", fixedSecond);
        var controls = DSharpCompiler.Compile(module + Caller("NamedConditional", choose, namedSecond) +
            Caller("NamedMatch", select, namedSecond), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the fixed named second reader controls: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("ConditionalThenFixed", choose, fixedInline) +
            Caller("MatchThenFixed", select, fixedInline), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected a fixed inline second reader after either selected first reader: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", choose.Replace("if message.second == 73", "if identity(message.second) == 73", StringComparison.Ordinal), fixedInline),
            Caller("Bad", select.Replace("when choice == 73", "when identity(choice) == 73", StringComparison.Ordinal), fixedInline),
            Caller("Bad", choose, "let secondPage = fabricatedPage()?"),
            Caller("Bad", select, fixedInline.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Caller("Bad", choose + "\nlet copied = firstPage.items", fixedInline, firstSource: "copied"),
            Caller("Bad", select, fixedInline + "\nlet copied = secondPage.items", secondSource: "copied"),
            Caller("Bad", choose, namedSecond.Replace("let secondPage = outcome?", "let copied = outcome\nlet secondPage = copied?", StringComparison.Ordinal)),
            Caller("Bad", select, fixedInline, secondSource: "firstPage.items"),
            Caller("Bad", choose, fixedInline, writer: "()"),
            Caller("Bad", select, fixedInline, result: "await relay(2, message with { first = 0 })")
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            await Accept(handle, Request(second: 73));
            await Reject<DivideByZeroException>(handle, Request(first: 74, second: 73, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(first: -1, second: 72, readOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(second: 76, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(second: 77, readOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(second: 79, readCleanup: 1));
            await Refuse(handle, Request(second: 78, readOpen: 0));
            foreach (var (request, expected) in new[] {
                (Request(first: -1, second: 71, readOpen: 0), "first reader refused"),
                (Request(readOpen: -1, writerOpen: 0), "second reader refused") })
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("readerDeclined", Result(pending), expected),
                    "a reader refusal must propagate after release and prevent later work");
            }
            """;
        await AssertGeneratedExecution(compiled, path, ["ConditionalThenFixed", "MatchThenFixed"], checks);
    }

    [Fact]
    public async Task HelperGuardsItemsFromTheFixedInlineSecondReader()
    {
        const string path = "helper-fixed-second-item-guard.ds";
        const string reader = """

            type Page { items: List<int>
                blockNext: bool }
            resource BatchReader(seed: int, cleanup: int) {
                async read(first: int, second: int, refusal: string): Result<Page, string> {
                    if seed < 0 { Error(refusal) }
                    else {
                        let items: List<int> = if seed == 0 { [] } else { [await later(first), second] }
                        Success(Page { items = items
                            blockNext = seed == 21 })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openBatchReader(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            fn fabricatedPage(): Result<Page, string> {
                Success(Page { items = [1]
                    blockNext = false })
            }
            fn readerDeclined(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string firstPrimary = """
            using reader = openBatchReader(
                if message.second == 71 || message.second == 72 { message.first }
                else { if message.second == 79 { 4 } else { 1 } },
                if message.second == 72 { 1 } else { 0 }) { await reader.read(2, 3, "first reader refused") }
            """;
        const string firstAlternate = "using reader = openBatchReader(if message.first == 74 { 0 } else { 2 }, 0)" +
            " { await reader.read(3, 2, \"first reader refused\") }";
        const string secondRead = "using reader = openBatchReader(if firstPage.blockNext { 0 } else { message.readOpen }, message.readCleanup)" +
            " { await reader.read(message.first, message.second, \"second reader refused\") }";
        const string firstWriter = "(using writer = openWriter(if message.second == 76 { 0 } else { 1 }, if message.second == 77 { 1 } else { 0 })" +
            " { await writer.put(item, if message.second == 78 { item } else { 0 }) })?";
        const string guard = "if refuseItem { return Error(\"writer declined\") } else { () }";
        const string fixedInline = "let secondPage = (" + secondRead + ")?";
        const string namedSecond = "let outcome = " + secondRead + "\nlet secondPage = outcome?";
        var conditional = "if message.second == 73 { " + firstAlternate + " } else { " + firstPrimary + " }";
        var matched = $$"""
            match message.second {
                choice when choice == 73 => {{firstAlternate}}
                _ => {{firstPrimary}}
            }
            """;
        static string InlineFirst(string selection) => "let firstPage = (" + selection + ")?";
        static string Body(string first, string second, string source, string itemGuard, string writer) => $$"""
            {{first}}
            {{Batch(firstWriter, "firstPage.items")}}
            {{second}}
            for item in {{source}} {
                let refuseItem = message.second == 80 && item == message.decline
                {{itemGuard}}
                {{writer}}
            }
            {{Invoke}}
            """;
        static string HelperBody(string name, string first, string second = fixedInline, string source = "secondPage.items",
            string itemGuard = guard, string writer = Outside) => $$"""

            actor {{name}} {
                async finish(marker: int, message: Request): Result<int, string> {
                    {{Body(first, second, source, itemGuard, writer)}}
                }
                Handle(message: Request): Result<int, string> { await finish(2, message) }
            }
            """;

        var module = Module + reader;
        var choose = InlineFirst(conditional);
        var select = InlineFirst(matched);
        var direct = "\nactor DirectControl { Handle(message: Request): Result<int, string> {\n" +
            Body(choose, fixedInline, "secondPage.items", guard, Outside) + "\n} }";
        var controls = DSharpCompiler.Compile(module + direct + HelperBody("NamedControl", select, namedSecond), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the direct and named reader guard controls: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + HelperBody("ConditionalThenGuard", choose) +
            HelperBody("MatchThenGuard", select), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected a pure item guard after the fixed inline second reader: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            HelperBody("Bad", choose, fixedInline + "\nlet copied = secondPage.items", source: "copied"),
            HelperBody("Bad", select, source: "firstPage.items"),
            HelperBody("Bad", choose, namedSecond.Replace("let secondPage = outcome?",
                "let copied = outcome\nlet secondPage = copied?", StringComparison.Ordinal)),
            HelperBody("Bad", select, "let secondPage = fabricatedPage()?"),
            HelperBody("Bad", choose, fixedInline.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            HelperBody("Bad", select, itemGuard: guard.Replace("if refuseItem", "if identity(message.decline) == item",
                StringComparison.Ordinal)),
            HelperBody("Bad", choose, writer: "()"),
            HelperBody("Bad", select).Replace("await finish(2, message)",
                "await finish(2, message with { first = 0 })", StringComparison.Ordinal),
            HelperBody("Bad", choose).Replace(Invoke, "await Invoke<Worker>(message with { first = 0 })", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            await Accept(handle, Request(second: 73));
            await Accept(handle, Request(first: 2, second: 80, decline: 7));
            await Refuse(handle, Request(second: 80, decline: 3, writerOpen: 0, writerCleanup: 1));
            await Refuse(handle, Request(first: 2, second: 80, decline: 80));
            await Refuse(handle, Request(second: 78, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 2, second: 80, decline: 80, writerCleanup: 1));
            await Reject<OverflowException>(handle, Request(second: 80, decline: 3, readCleanup: 1, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(second: 76, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(second: 77, readOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(second: 79, readCleanup: 1));
            await Reject<DivideByZeroException>(handle, Request(first: 74, second: 73, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(first: -1, second: 72, readOpen: 0));
            foreach (var (request, reason) in new[] {
                (Request(first: -1, second: 71, readOpen: 0), "first reader refused"),
                (Request(readOpen: -1, writerOpen: 0), "second reader refused") })
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("readerDeclined", Result(pending), reason),
                    "a reader refusal must release its reader before preventing later work");
            }
            """;
        await AssertGeneratedExecution(compiled, path, ["ConditionalThenGuard", "MatchThenGuard"], checks);
    }

    [Fact]
    public async Task HelperGuardsItemsFromAnOptionalFixedInlineSecondReader()
    {
        const string path = "helper-optional-fixed-second-item-guard.ds";
        const string reader = """

            resource BatchReader(seed: int, cleanup: int) {
                async read(first: int, second: int, refusal: string): Result<List<int>, string> {
                    if seed < 0 { Error(refusal) }
                    else {
                        let items: List<int> = if seed == 0 { [] } else { [await later(first), second] }
                        Success(items)
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openBatchReader(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            fn fabricatedList(): Result<List<int>, string> { Success([1]) }
            fn readerDeclined(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string primary = """
            using reader = openBatchReader(
                if message.second == 71 || message.second == 72 { message.first } else { 1 },
                if message.second == 72 { 1 } else { 0 }) { await reader.read(2, 3, "first reader refused") }
            """;
        const string alternate = "using reader = openBatchReader(if message.first == 74 { 0 } else { 2 }, 0)" +
            " { await reader.read(3, 2, \"first reader refused\") }";
        const string second = "using reader = openBatchReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second, \"second reader refused\") }";
        const string firstWriter = "(using writer = openWriter(if message.second == 76 { 0 } else { 1 }, if message.second == 77 { 1 } else { 0 })" +
            " { await writer.put(item, if message.second == 78 { item } else { 0 }) })?";
        const string fixedInline = "let items = (" + second + ")?";
        const string namedSecond = "let outcome = " + second + "\nlet items = outcome?";
        const string guard = "if refuseItem { return Error(\"writer declined\") } else { () }";
        var conditional = "let firstItems = (if message.second == 73 { " + alternate + " } else { " + primary + " })?";
        var matched = $$"""
            let firstItems = (match message.second {
                choice when choice == 73 => {{alternate}}
                _ => {{primary}}
            })?
            """;

        static string HelperBody(string name, string first, bool runInThen = false, string read = fixedInline,
            string source = "items", string itemGuard = guard, string writer = Outside)
        {
            var batch = $$"""
                {{read}}
                for item in {{source}} {
                    let refuseItem = message.second == 80 && item == message.decline
                    {{itemGuard}}
                    {{writer}}
                }
                """;
            var optional = runInThen ? "if message.first != 4 {\n" + batch + "\n} else { () }"
                : "if message.first == 4 { () } else {\n" + batch + "\n}";
            return $$"""

                actor {{name}} {
                    async finish(marker: int, message: Request): Result<int, string> {
                        {{first}}
                        {{Batch(firstWriter, "firstItems")}}
                        {{optional}}
                        {{Invoke}}
                    }
                    Handle(message: Request): Result<int, string> { await finish(2, message) }
                }
                """;
        }

        var module = Module + reader;
        var controls = DSharpCompiler.Compile(module + HelperBody("NamedElse", conditional, read: namedSecond) +
            HelperBody("NamedThen", matched, runInThen: true, read: namedSecond), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the named optional fixed reader controls: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + HelperBody("ConditionalElse", conditional) +
            HelperBody("ConditionalThen", conditional, runInThen: true) + HelperBody("MatchElse", matched) +
            HelperBody("MatchThen", matched, runInThen: true), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected an item guard in either optional second reader arm: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            HelperBody("Bad", conditional, read: fixedInline + "\nlet copied = items", source: "copied"),
            HelperBody("Bad", matched, runInThen: true, source: "firstItems"),
            HelperBody("Bad", conditional, read: namedSecond.Replace("let items = outcome?",
                "let copied = outcome\nlet items = copied?", StringComparison.Ordinal)),
            HelperBody("Bad", matched, runInThen: true, read: "let items = fabricatedList()?"),
            HelperBody("Bad", conditional, read: fixedInline.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            HelperBody("Bad", matched, itemGuard: guard.Replace("if refuseItem", "if identity(message.decline) == item", StringComparison.Ordinal)),
            HelperBody("Bad", conditional, runInThen: true, writer: "()"),
            HelperBody("Bad", matched).Replace("await finish(2, message)",
                "await finish(2, message with { first = 0 })", StringComparison.Ordinal),
            HelperBody("Bad", conditional).Replace(Invoke, "await Invoke<Worker>(message with { first = 0 })", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            await Accept(handle, Request(first: 4, readOpen: 0, readCleanup: 1, writerOpen: 0));
            await Accept(handle, Request(second: 73));
            await Reject<DivideByZeroException>(handle, Request(first: 4, second: 76, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(first: 4, second: 77, readOpen: 0));
            await Refuse(handle, Request(first: 4, second: 78, readOpen: 0));
            await Refuse(handle, Request(second: 80, decline: 3, writerOpen: 0, writerCleanup: 1));
            await Reject<OverflowException>(handle, Request(second: 80, decline: 3, readCleanup: 1, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 74, second: 73, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(first: -1, second: 72, readOpen: 0));
            foreach (var (request, reason) in new[] {
                (Request(first: -1, second: 71, readOpen: 0), "first reader refused"),
                (Request(readOpen: -1, writerOpen: 0), "second reader refused") })
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("readerDeclined", Result(pending), reason),
                    "a reader refusal must finish its release before preventing later work");
            }
            """;
        await AssertGeneratedExecution(compiled, path, ["ConditionalElse", "ConditionalThen", "MatchElse", "MatchThen"], checks);
    }

    [Fact]
    public async Task HelperGuardsFixedSecondItemsAfterAnOptionalFirstBatch()
    {
        const string path = "helper-optional-first-required-item-guard.ds";
        const string reader = """

            resource BatchReader(seed: int, cleanup: int) {
                async read(first: int, second: int, refusal: string): Result<List<int>, string> {
                    if seed < 0 { Error(refusal) }
                    else {
                        let items: List<int> = if seed == 0 { [] } else { [await later(first), second] }
                        Success(items)
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openBatchReader(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            fn fabricatedList(): Result<List<int>, string> { Success([1]) }
            fn readerDeclined(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string primary = """
            using reader = openBatchReader(
                if message.second == 71 || message.second == 72 { message.first } else { 1 },
                if message.second == 72 { 1 } else { 0 }) { await reader.read(2, 3, "first reader refused") }
            """;
        const string alternate = "using reader = openBatchReader(if message.first == 74 { 0 } else { 2 }, 0)" +
            " { await reader.read(3, 2, \"first reader refused\") }";
        const string second = "using reader = openBatchReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second, \"second reader refused\") }";
        const string firstWriter = "(using writer = openWriter(if message.second == 76 { 0 } else { 1 }, if message.second == 77 { 1 } else { 0 })" +
            " { await writer.put(item, if message.second == 78 { item } else { 0 }) })?";
        const string fixedInline = "let items = (" + second + ")?";
        const string namedSecond = "let outcome = " + second + "\nlet items = outcome?";
        const string guard = "if refuseItem { return Error(\"writer declined\") } else { () }";
        var conditional = "let firstItems = (if message.second == 73 { " + alternate + " } else { " + primary + " })?";
        var matched = $$"""
            let firstItems = (match message.second {
                choice when choice == 73 => {{alternate}}
                _ => {{primary}}
            })?
            """;

        static string Body(string first, bool runInThen, string read, string source, string itemGuard, string writer,
            bool secondIsOptional)
        {
            var firstBatch = first + "\n" + Batch(firstWriter, "firstItems");
            var optional = runInThen ? "if message.first != 4 {\n" + firstBatch + "\n} else { () }"
                : "if message.first == 4 { () } else {\n" + firstBatch + "\n}";
            var secondBatch = $$"""
                {{read}}
                for item in {{source}} {
                    let refuseItem = message.second == 80 && item == message.decline
                    {{itemGuard}}
                    {{writer}}
                }
                """;
            if (secondIsOptional) secondBatch = "if message.second != 84 {\n" + secondBatch + "\n} else { () }";
            return optional + "\n" + secondBatch + "\n" + Invoke;
        }

        static string HelperBody(string name, string first, bool runInThen = false, string read = fixedInline,
            string source = "items", string itemGuard = guard, string writer = Outside, bool secondIsOptional = false) => $$"""

            actor {{name}} {
                async finish(marker: int, message: Request): Result<int, string> {
                    {{Body(first, runInThen, read, source, itemGuard, writer, secondIsOptional)}}
                }
                Handle(message: Request): Result<int, string> { await finish(2, message) }
            }
            """;

        var module = Module + reader;
        var direct = "\nactor DirectControl { Handle(message: Request): Result<int, string> {\n" +
            Body(conditional, false, fixedInline, "items", guard, Outside, false) + "\n} }";
        var controls = DSharpCompiler.Compile(module + direct + HelperBody("NamedControl", matched, runInThen: true,
            read: namedSecond), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the direct and named required reader controls: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + HelperBody("OptionalConditionalElse", conditional) +
            HelperBody("OptionalConditionalThen", conditional, runInThen: true) + HelperBody("OptionalMatchElse", matched) +
            HelperBody("OptionalMatchThen", matched, runInThen: true), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected a guarded required reader after either optional first batch arm: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            HelperBody("Bad", conditional, read: fixedInline + "\nlet copied = items", source: "copied"),
            HelperBody("Bad", matched, read: namedSecond.Replace("let items = outcome?",
                "let copied = outcome\nlet items = copied?", StringComparison.Ordinal)),
            HelperBody("Bad", conditional, runInThen: true, read: "let items = fabricatedList()?"),
            HelperBody("Bad", matched, read: fixedInline.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            HelperBody("Bad", conditional, runInThen: true, itemGuard: guard.Replace("if refuseItem",
                "if identity(message.decline) == item", StringComparison.Ordinal)),
            HelperBody("Bad", matched, writer: "()"),
            HelperBody("Bad", conditional, secondIsOptional: true),
            HelperBody("Bad", matched).Replace("await finish(2, message)",
                "await finish(2, message with { first = 0 })", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);
        var escaped = DSharpCompiler.Compile(module + HelperBody("Escaped", conditional, source: "firstItems"), path);
        Assert.True(escaped.CSharp is null && escaped.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2007" && diagnostic.Path == path),
            $"Expected the optional first reader's list to stay in its arm: {string.Join("; ", escaped.Diagnostics)}");

        const string checks = """
            await Accept(handle, Request(first: 4, second: 76));
            await Accept(handle, Request(second: 73));
            await Accept(handle, Request(first: 2, second: 80, decline: 7));
            await Refuse(handle, Request(first: 4, second: 80, decline: 4, writerOpen: 0, writerCleanup: 1));
            await Refuse(handle, Request(first: 2, second: 80, decline: 80));
            await Refuse(handle, Request(second: 78, readOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 4, second: 77, readOpen: 0, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(first: 4, second: 80, decline: 4, readCleanup: 1, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 2, second: 80, decline: 80, writerCleanup: 1));
            await Reject<DivideByZeroException>(handle, Request(second: 76, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(second: 77, readOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 74, second: 73, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(first: -1, second: 72, readOpen: 0));
            foreach (var (request, reason) in new[] {
                (Request(first: -1, second: 71, readOpen: 0), "first reader refused"),
                (Request(first: 4, second: 77, readOpen: -1, writerOpen: 0), "second reader refused") })
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("readerDeclined", Result(pending), reason),
                    "a reader refusal must complete release and prevent later work");
            }
            """;
        await AssertGeneratedExecution(compiled, path,
            ["OptionalConditionalElse", "OptionalConditionalThen", "OptionalMatchElse", "OptionalMatchThen"], checks);
    }

    [Fact]
    public async Task HelperGuardsItemsInTheOptionalFixedFirstReader()
    {
        const string path = "helper-optional-fixed-first-item-guard.ds";
        const string firstReader = """

            resource OptionalReader(seed: int, cleanup: int) {
                async read(): Result<List<int>, string> {
                    if seed < 0 { Error("first reader refused") } else { Success([await later(2), 3]) }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openOptionalReader(divisor: int, cleanup: int): OptionalReader { OptionalReader(84 / divisor, cleanup) }
            fn fabricatedList(): Result<List<int>, string> { Success([1]) }
            fn firstReaderRefused(result: Result<int, string>): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == "first reader refused"
                }
            }
            """;
        const string scope = "using reader = openOptionalReader(" +
            "if message.second == 79 { if message.first == 4 || message.first == 74 { 0 } else { message.first } } else { 1 }, " +
            "if message.second == 81 && message.first == 72 { 1 } else { 0 }) { await reader.read() }";
        const string fixedRead = "let firstItems = (" + scope + ")?";
        const string namedRead = "let outcome = " + scope + "\nlet firstItems = outcome?";
        const string guard = """
            let declineItem = message.second == 81 && item == message.decline
            if declineItem { return Error("writer declined") } else { () }
            """;
        const string firstWrite = """
            (using writer = openWriter(
                if message.second == 82 || (message.second == 81 && item == message.decline) { 0 } else { 1 },
                if message.second == 83 { 1 } else { 0 }) {
                    await writer.put(item, if message.second == 84 || message.second == 83 { item } else { 0 })
                })?
            """;

        static string Caller(string name, bool firstInThen = true, string firstRead = fixedRead,
            string source = "firstItems", string itemGuard = guard, string writer = firstWrite,
            string secondSource = "items", bool secondIsOptional = false)
        {
            var firstBatch = $"{firstRead}\nfor item in {source} {{\n{itemGuard}\n{writer}\n}}";
            var optional = firstInThen ? "if message.first != 4 {\n" + firstBatch + "\n} else { () }"
                : "if message.first == 4 { () } else {\n" + firstBatch + "\n}";
            var secondBatch = Read + "\n" + Batch(Outside, secondSource);
            if (secondIsOptional) secondBatch = "if message.second == 8 {\n" + secondBatch + "\n} else { () }";
            return $$"""

                actor {{name}} {
                    async finish(marker: int, message: Request): Result<int, string> {
                        {{optional}}
                        {{secondBatch}}
                        {{Invoke}}
                    }
                    Handle(message: Request): Result<int, string> { await finish(2, message) }
                }
                """;
        }

        var module = Module + firstReader;
        var selectedRead = "let firstItems = (if message.second == 73 { " + scope + " } else { " + scope + " })?";
        var controls = DSharpCompiler.Compile(module + Caller("UnguardedControl", itemGuard: "") +
            Caller("NamedControl", firstRead: namedRead) + Caller("SelectedControl", firstRead: selectedRead), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected unguarded, named and selected optional first controls: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("FixedThen") + Caller("FixedElse", firstInThen: false), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected either optional fixed first reader to support its own item guard: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", firstRead: fixedRead + "\nlet copied = firstItems", source: "copied"),
            Caller("Bad", firstRead: namedRead.Replace("let firstItems = outcome?",
                "let copied = outcome\nlet firstItems = copied?", StringComparison.Ordinal)),
            Caller("Bad", firstRead: "let firstItems = fabricatedList()?"),
            Caller("Bad", firstRead: fixedRead.Replace("await reader.read()",
                "let ignored = " + Invoke + "\nawait reader.read()", StringComparison.Ordinal)),
            Caller("Bad", itemGuard: guard.Replace("item == message.decline", "identity(item) == message.decline", StringComparison.Ordinal)),
            Caller("Bad", writer: "()"),
            Caller("Bad", firstInThen: false, secondIsOptional: true),
            Caller("Bad").Replace("await finish(2, message)", "await finish(2, message with { first = 0 })", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);
        var escaped = DSharpCompiler.Compile(module + Caller("Escaped", secondSource: "firstItems"), path);
        Assert.True(escaped.CSharp is null && escaped.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2007" && diagnostic.Path == path),
            $"Expected the fixed reader's list to stay within the optional arm: {string.Join("; ", escaped.Diagnostics)}");

        const string checks = """
            await Accept(handle, Request(first: 4, second: 79));
            await Accept(handle, Request(second: 81, decline: 7));
            await Refuse(handle, Request(second: 81, decline: 2, readOpen: 0));
            await Refuse(handle, Request(second: 84, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 72, second: 81, decline: 2, readOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 74, second: 79, readCleanup: 1));
            await Reject<DivideByZeroException>(handle, Request(second: 82, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(second: 83, readOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 4, second: 79, readOpen: 0));
            var request = Request(first: -1, second: 79, readOpen: 0);
            var dispatcher = new Dispatcher(request);
            var pending = Start(handle, request, dispatcher);
            await pending.WaitAsync(Timeout);
            Require(dispatcher.Calls == 0 && (bool)Call("firstReaderRefused", Result(pending)),
                "first reader refusal must prevent the required second acquisition and Invoke");
            """;
        await AssertGeneratedExecution(compiled, path, ["FixedThen", "FixedElse"], checks);
    }

    [Fact]
    public async Task HelperPreparesItemsFromOneFixedInlineReader()
    {
        const string path = "helper-single-fixed-reader-preparation.ds";
        const string reader = """

            resource BatchReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<List<int>, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed == 0 { [] } else { [await later(first), second] }
                        Success(items)
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openBatchReader(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            fn fabricatedList(): Result<List<int>, string> { Success([1]) }
            fn readerRefused(result: Result<int, string>): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == "reader refused"
                }
            }
            type OutputRequest { items: List<int> }
            actor OutputWorker { Handle(message: OutputRequest): Result<int, string> { Success(42) } }
            """;
        const string scope = "using reader = openBatchReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string fixedRead = "let items = (" + scope + ")?";
        const string namedRead = "let outcome = " + scope + "\nlet items = outcome?";
        const string guard = """
            let refuse = message.second == 80 && item == message.decline
            if refuse { return Error("writer declined") } else { () }
            """;
        const string settings = "let divisor = if item < 0 { 0 } else { message.writerOpen }";
        const string adjustedWriter = "(using writer = openWriter(divisor, message.writerCleanup) { " + Write + " })?";
        const string combined = guard + "\n" + settings;

        static string Caller(string name, string read = fixedRead, string prepare = guard,
            string source = "items", string writer = Outside, string additional = "", string result = Invoke) => $$"""

            actor {{name}} {
                async finish(marker: int, message: Request): Result<int, string> {
                    {{read}}
                    for item in {{source}} {
                        {{prepare}}
                        {{writer}}
                    }
                    {{additional}}
                    {{result}}
                }
                Handle(message: Request): Result<int, string> { await finish(2, message) }
            }
            """;

        var module = Module + reader;
        var controls = DSharpCompiler.Compile(module + Caller("PlainControl", prepare: "") +
            Caller("NamedControl", read: namedRead, prepare: combined, writer: adjustedWriter) +
            Caller("DerivedControl", prepare: "", result: "await Invoke<OutputWorker>(OutputRequest { items = items })"), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the fixed plain and named prepared controls: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("GuardedReader") +
            Caller("PreparedReader", prepare: settings, writer: adjustedWriter) +
            Caller("GuardedPreparedReader", prepare: combined, writer: adjustedWriter), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected a pure guard or writer settings on the fixed reader's list: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", read: fixedRead + "\nlet copied = items", source: "copied"),
            Caller("Bad", read: namedRead.Replace("let items = outcome?",
                "let copied = outcome\nlet items = copied?", StringComparison.Ordinal)),
            Caller("Bad", read: "let items = fabricatedList()?"),
            Caller("Bad", read: fixedRead.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Caller("Bad", prepare: guard.Replace("item == message.decline", "identity(item) == message.decline",
                StringComparison.Ordinal)),
            Caller("Bad", prepare: settings.Replace("if item", "if identity(item)", StringComparison.Ordinal), writer: adjustedWriter),
            Caller("Bad", writer: "()"),
            Caller("Bad", source: "[message.first, message.second]"),
            Caller("Bad", additional: "let next = (" + scope + ")?\n" + Batch(Outside, "next")),
            Caller("Bad", result: "await Invoke<Worker>(message with { first = 0 })"),
            Caller("Bad").Replace("await finish(2, message)",
                "await finish(2, message with { first = 0 })", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            await Accept(handle, Request(first: 2, second: 80, decline: 7));
            await Reject<OverflowException>(handle, Request(readOpen: -1, readCleanup: 1, writerOpen: 0));
            if (name != names[1])
            {
                await Refuse(handle, Request(second: 80, decline: 3, writerOpen: 0, writerCleanup: 1));
                await Refuse(handle, Request(first: 2, second: 80, decline: 80));
                await Reject<OverflowException>(handle, Request(first: 2, second: 80, decline: 80, writerCleanup: 1));
            }
            if (name != names[0])
            {
                await Reject<DivideByZeroException>(handle, Request(first: -1));
                await Reject<DivideByZeroException>(handle, Request(second: -1));
                await Reject<OverflowException>(handle, Request(second: -1, writerCleanup: 1));
            }
            var refusal = Request(readOpen: -1, writerOpen: 0);
            var dispatcher = new Dispatcher(refusal);
            var pending = Start(handle, refusal, dispatcher);
            await pending.WaitAsync(Timeout);
            Require(dispatcher.Calls == 0 && (bool)Call("readerRefused", Result(pending)),
                "a reader refusal must complete release before suppressing its writers and Invoke");
            """;
        await AssertGeneratedExecution(compiled, path, ["GuardedReader", "PreparedReader", "GuardedPreparedReader"], checks);
    }

    [Fact]
    public async Task HelperPreparesFixedSecondItemsAfterANamedFirstBatch()
    {
        const string path = "helper-named-first-fixed-second.ds";
        const string reader = """

            resource StageReader(seed: int, cleanup: int) {
                async read(first: int, second: int, reason: string): Result<List<int>, string> {
                    if seed < 0 { Error(reason) }
                    else {
                        let items: List<int> = if seed == 0 { [] } else { [await later(first), second] }
                        Success(items)
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openStageReader(divisor: int, cleanup: int): StageReader { StageReader(84 / divisor, cleanup) }
            fn fabricatedList(): Result<List<int>, string> { Success([1]) }
            fn readerRefused(result: Result<int, string>, expected: string): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == expected
                }
            }
            """;
        const string first = """
            let firstOutcome = using reader = openStageReader(if message.second == 79 || message.second == 78 { message.first } else { 1 }, if message.second == 78 { 1 } else { 0 }) { await reader.read(2, 3, "first reader refused") }
            let firstItems = firstOutcome?
            for item in firstItems {
                (using writer = openWriter(if message.second == 76 { 0 } else { 1 }, 0) { await writer.put(item, 0) })?
            }
            """;
        const string scope = "using reader = openStageReader(message.readOpen, message.readCleanup)" +
            " { await reader.read(message.first, message.second, \"second reader refused\") }";
        const string fixedRead = "let items = (" + scope + ")?";
        const string namedRead = "let outcome = " + scope + "\nlet items = outcome?";
        const string preparation = """
            let refuse = message.second == 80 && item == message.decline
            if refuse { return Error("writer declined") } else { () }
            let divisor = if item < 0 { 0 } else { message.writerOpen }
            """;
        const string adjustedWriter = "(using writer = openWriter(divisor, message.writerCleanup) { " + Write + " })?";

        static string Caller(string name, bool? secondInThen = null, string read = fixedRead,
            string source = "items", string prepare = preparation, string writer = adjustedWriter)
        {
            var second = $"{read}\nfor item in {source} {{\n{prepare}\n{writer}\n}}";
            second = secondInThen switch
            {
                true => "if message.first != 4 {\n" + second + "\n} else { () }",
                false => "if message.first == 4 { () } else {\n" + second + "\n}",
                null => second
            };
            return $$"""

                actor {{name}} {
                    async finish(marker: int, message: Request): Result<int, string> {
                        {{first}}
                        {{second}}
                        {{Invoke}}
                    }
                    Handle(message: Request): Result<int, string> { await finish(2, message) }
                }
                """;
        }

        var module = Module + reader;
        var controls = DSharpCompiler.Compile(module + Caller("PlainFixed", prepare: "", writer: Outside) +
            Caller("NamedRequired", read: namedRead) + Caller("NamedOptional", false, namedRead), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected unprepared and named second reader controls: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("RequiredFixed") + Caller("OptionalThen", true) +
            Caller("OptionalElse", false), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected prepared fixed second readers after the named first batch: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", true, source: "firstItems"),
            Caller("Bad", false, read: fixedRead + "\nlet copied = items", source: "copied"),
            Caller("Bad", false, read: namedRead.Replace("let items = outcome?",
                "let copied = outcome\nlet items = copied?", StringComparison.Ordinal)),
            Caller("Bad").Replace("let firstItems = firstOutcome?",
                "let copied = firstOutcome\nlet firstItems = copied?", StringComparison.Ordinal),
            Caller("Bad", read: "let items = fabricatedList()?"),
            Caller("Bad", true, fixedRead.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Caller("Bad", true, prepare: preparation.Replace("if item < 0", "if identity(item) < 0", StringComparison.Ordinal)),
            Caller("Bad", false, writer: "()"),
            Caller("Bad", true).Replace(Invoke, "await Invoke<Worker>(message with { first = 0 })", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            await Accept(handle, Request(second: 80, decline: 7));
            await Refuse(handle, Request(second: 80, decline: 3, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: -1));
            await Reject<OverflowException>(handle, Request(second: 80, decline: 3, readCleanup: 1, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 4, second: 76, readOpen: 0));
            await Reject<OverflowException>(handle, Request(first: -1, second: 78, readOpen: 0));
            if (name == names[0])
                await Reject<DivideByZeroException>(handle, Request(first: 4, readOpen: 0, writerOpen: 0));
            else
                await Accept(handle, Request(first: 4, readOpen: 0, writerOpen: 0));
            foreach (var (request, expected) in new[] {
                (Request(first: -1, second: 79, readOpen: 0), "first reader refused"),
                (Request(readOpen: -1, writerOpen: 0), "second reader refused") })
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("readerRefused", Result(pending), expected),
                    "the reader must finish release before its refusal prevents later work");
            }
            """;
        await AssertGeneratedExecution(compiled, path, ["RequiredFixed", "OptionalThen", "OptionalElse"], checks);
    }

    [Fact]
    public async Task HelperComputesImmutableSettingsBeforeItsReaderBatch()
    {
        const string path = "helper-leading-reader-settings.ds";
        const string reader = """

            resource BatchReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<List<int>, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed == 0 { [] } else { [await later(first), second] }
                        Success(items)
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openBatchReader(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            fn fabricatedList(): Result<List<int>, string> { Success([1]) }
            fn readerRefused(result: Result<int, string>): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == "reader refused"
                }
            }
            """;
        const string divisor = "if marker == 2 && message.second == 83 { 0 } else { message.readOpen }";
        const string cleanup = "if message.second == 84 { 1 } else { message.readCleanup }";
        const string settings = "let divisor = " + divisor + "\nlet cleanup = " + cleanup;
        const string primary = "using reader = openBatchReader(divisor, cleanup)" +
            " { await reader.read(message.first, message.second) }";
        const string alternate = "using reader = openBatchReader(divisor, cleanup)" +
            " { await reader.read(message.second, message.first) }";
        const string fixedRead = "let items = (" + primary + ")?";
        const string namedRead = "let outcome = " + primary + "\nlet items = outcome?";
        const string guard = """
            let refuse = message.second == 80 && item == message.decline
            if refuse { return Error("writer declined") } else { () }
            """;
        var selectedRead = $$"""
            let items = (match message.decline {
                choice when choice == 99 => {{alternate}}
                _ => {{primary}}
            })?
            """;

        static string Caller(string name, string read = fixedRead, string preparation = settings,
            string source = "items", string writer = Outside, string additional = "", string result = Invoke) => $$"""

            actor {{name}} {
                async finish(marker: int, message: Request): Result<int, string> {
                    {{preparation}}
                    {{read}}
                    for item in {{source}} {
                        {{guard}}
                        {{writer}}
                    }
                    {{additional}}
                    {{result}}
                }
                Handle(message: Request): Result<int, string> { await finish(2, message) }
            }
            """;

        var module = Module + reader;
        var inlineControl = fixedRead.Replace("divisor, cleanup", divisor + ", " + cleanup, StringComparison.Ordinal);
        var control = DSharpCompiler.Compile(module + Caller("InlineControl", read: inlineControl, preparation: ""), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0,
            $"Expected the equivalent inline acquisition settings to compile: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("PreparedFixed") + Caller("PreparedNamed", read: namedRead) +
            Caller("PreparedSelected", read: selectedRead), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected checked reader batches after their immutable acquisition settings: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", preparation: "let divisor = identity(message.readOpen)\nlet cleanup = message.readCleanup"),
            Caller("Bad", preparation: "let divisor = 2147483647 + message.first\nlet cleanup = message.readCleanup"),
            Caller("Bad", read: fixedRead + "\nlet alias = items", source: "alias"),
            Caller("Bad", read: namedRead.Replace("let items = outcome?",
                "let alias = outcome\nlet items = alias?", StringComparison.Ordinal)),
            Caller("Bad", read: "let items = fabricatedList()?"),
            Caller("Bad", read: fixedRead.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Caller("Bad", writer: "()"),
            Caller("Bad", source: "[message.first, message.second]"),
            Caller("Bad", additional: "let next = (" + primary + ")?\n" + Batch(Outside, "next")),
            Caller("Bad", result: "await Invoke<Worker>(message with { first = 0 })"),
            Caller("Bad").Replace("await finish(2, message)",
                "await finish(2, message with { first = 0 })", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);

        const string checks = """
            await Accept(handle, Request(decline: 99));
            await Accept(handle, Request(first: 2, second: 80, decline: 7));
            await Refuse(handle, Request(second: 80, decline: 3, writerOpen: 0, writerCleanup: 1));
            await Refuse(handle, Request(first: 2, second: 80, decline: 80));
            await Reject<DivideByZeroException>(handle, Request(second: 83, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(second: 84, writerOpen: 0));
            await Reject<OverflowException>(handle, Request(first: 2, second: 80, decline: 80, writerCleanup: 1));
            await Reject<OverflowException>(handle, Request(readOpen: -1, readCleanup: 1, writerOpen: 0));

            var refusal = Request(readOpen: -1, writerOpen: 0);
            var dispatcher = new Dispatcher(refusal);
            var pending = Start(handle, refusal, dispatcher);
            await pending.WaitAsync(Timeout);
            Require(dispatcher.Calls == 0 && (bool)Call("readerRefused", Result(pending)),
                "a reader refusal must release before preventing writers and Invoke");
            """;
        await AssertGeneratedExecution(compiled, path, ["PreparedFixed", "PreparedNamed", "PreparedSelected"], checks);
    }

    [Fact]
    public async Task HelperKeepsAcquisitionSettingsInTheOptionalBatchArm()
    {
        const string path = "helper-optional-arm-reader-settings.ds";
        const string reader = """

            resource OptionalBatchReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<List<int>, string> {
                    if seed < 0 { Error("reader refused") }
                    else {
                        let items: List<int> = if seed == 0 { [] } else { [await later(first), second] }
                        Success(items)
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openBatchReader(divisor: int, cleanup: int): OptionalBatchReader { OptionalBatchReader(84 / divisor, cleanup) }
            fn fabricatedList(): Result<List<int>, string> { Success([1]) }
            fn readerRefused(result: Result<int, string>): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == "reader refused"
                }
            }
            """;
        const string required = """
            let requiredOutcome = using reader = openBatchReader(1, 0) { await reader.read(2, 3) }
            let requiredItems = requiredOutcome?
            for item in requiredItems {
                (using writer = openWriter(if message.second == 84 { 0 } else { 1 }, 0) { await writer.put(item, 0) })?
            }
            """;
        const string settings = """
            let opening = if marker == 2 && message.second == 83 { 0 } else { message.readOpen }
            let cleanup = if message.second == 82 { 1 } else { message.readCleanup }
            """;
        const string scope = "using reader = openBatchReader(opening, cleanup) { await reader.read(message.first, message.second) }";
        const string inlineScope = "using reader = openBatchReader(if marker == 2 && message.second == 83 { 0 } else { message.readOpen }, " +
            "if message.second == 82 { 1 } else { message.readCleanup }) { await reader.read(message.first, message.second) }";
        const string fixedRead = "let items = (" + scope + ")?";
        const string namedRead = "let outcome = " + scope + "\nlet items = outcome?";

        static string Caller(string name, bool optionalFirst = false, bool inThen = true,
            string prepare = settings, string read = fixedRead, string source = "items",
            string writer = Outside, bool bothOptional = false)
        {
            var batch = prepare + "\n" + read + "\n" + Batch(writer, source);
            var optional = inThen ? "if message.first != 4 {\n" + batch + "\n} else { () }"
                : "if message.first == 4 { () } else {\n" + batch + "\n}";
            var other = bothOptional ? "if message.second != 8 {\n" + required + "\n} else { () }" : required;
            var stages = optionalFirst ? optional + "\n" + other : other + "\n" + optional;
            return $$"""

                actor {{name}} {
                    async finish(marker: int, message: Request): Result<int, string> {
                        {{stages}}
                        {{Invoke}}
                    }
                    Handle(message: Request): Result<int, string> { await finish(2, message) }
                }
                """;
        }

        var selected = "let items = (if message.second == 73 { " + scope.Replace("message.first, message.second",
            "message.second, message.first", StringComparison.Ordinal) + " } else { " + scope + " })?";
        var module = Module + reader;
        var controls = DSharpCompiler.Compile(module + Caller("InlineFirst", optionalFirst: true, prepare: "",
            read: "let items = (" + inlineScope + ")?") + Caller("InlineSecond", prepare: "",
            read: "let outcome = " + inlineScope + "\nlet items = outcome?"), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected equivalent inline settings in either batch position: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("FixedFirst", optionalFirst: true) +
            Caller("NamedFirst", optionalFirst: true, inThen: false, read: namedRead) + Caller("FixedSecond") +
            Caller("SelectedSecond", inThen: false, read: selected), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected immutable settings within each optional arm: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", prepare: "let opening = 2147483647 + message.first\nlet cleanup = message.readCleanup"),
            Caller("Bad", optionalFirst: true, prepare: settings.Replace("message.readCleanup", "identity(message.readCleanup)",
                StringComparison.Ordinal)),
            Caller("Bad", read: fixedRead + "\nlet copied = items", source: "copied"),
            Caller("Bad", source: "requiredItems"),
            Caller("Bad", read: namedRead.Replace("let items = outcome?", "let copied = outcome\nlet items = copied?",
                StringComparison.Ordinal)),
            Caller("Bad", read: "let items = fabricatedList()?"),
            Caller("Bad", read: fixedRead.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Caller("Bad", writer: "()"),
            Caller("Bad", optionalFirst: true, bothOptional: true),
            Caller("Bad").Replace(Invoke, "await Invoke<Worker>(message with { first = 0 })", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);
        var escaped = DSharpCompiler.Compile(module + Caller("Escaped").Replace(Invoke,
            "let escaped = opening\n" + Invoke, StringComparison.Ordinal), path);
        Assert.True(escaped.CSharp is null && escaped.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2007" && diagnostic.Path == path),
            $"Expected optional acquisition settings to remain in their own arm: {string.Join("; ", escaped.Diagnostics)}");

        const string checks = """
            await Accept(handle, Request(second: 73));
            await Accept(handle, Request(first: 4, second: 83, readOpen: 0, readCleanup: 1, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 4, second: 84, readOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(second: 83, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(second: 82, writerOpen: 0));
            if (name == names[0] || name == names[1])
                await Reject<OverflowException>(handle, Request(second: 84, readCleanup: 1));
            else
                await Reject<DivideByZeroException>(handle, Request(second: 84, readCleanup: 1));
            var refusal = Request(readOpen: -1, writerOpen: 0);
            var dispatcher = new Dispatcher(refusal);
            var pending = Start(handle, refusal, dispatcher);
            await pending.WaitAsync(Timeout);
            Require(dispatcher.Calls == 0 && (bool)Call("readerRefused", Result(pending)),
                "reader refusal must complete release before preventing its writers and Invoke");
            """;
        await AssertGeneratedExecution(compiled, path, ["FixedFirst", "NamedFirst", "FixedSecond", "SelectedSecond"], checks);
    }

    [Fact]
    public async Task HelperPreparesItemsFromAPlainReader()
    {
        const string path = "helper-plain-reader-item-preparation.ds";
        const string guard = """
            let refuse = message.second == 80 && item == message.decline
            if refuse { return Error("writer declined") } else { () }
            """;
        const string settings = "let divisor = if item < 0 { 0 } else { message.writerOpen }";
        const string adjustedWriter = "(using writer = openWriter(divisor, message.writerCleanup) { " + Write + " })?";
        const string combined = guard + "\n" + settings;
        const string outputWorker = """

            type OutputRequest { items: List<int> }
            actor OutputWorker { Handle(message: OutputRequest): Result<int, string> { Success(42) } }
            """;

        static string Caller(string name, string read = Read, string prepare = guard, string source = "items",
            string writer = Outside, string additional = "", string result = Invoke) => $$"""

            actor {{name}} {
                async finish(marker: int, message: Request): Result<int, string> {
                    {{read}}
                    for item in {{source}} {
                        {{prepare}}
                        {{writer}}
                    }
                    {{additional}}
                    {{result}}
                }
                Handle(message: Request): Result<int, string> { await finish(2, message) }
            }
            """;

        var controls = DSharpCompiler.Compile(Module + outputWorker + Caller("PlainControl", prepare: "") +
            Caller("DerivedControl", prepare: "", result: "await Invoke<OutputWorker>(OutputRequest { items = items })"), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected the plain reader controls: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(Module + Caller("GuardedPlainReader") +
            Caller("PreparedPlainReader", prepare: settings, writer: adjustedWriter) +
            Caller("GuardedPreparedPlainReader", prepare: combined, writer: adjustedWriter), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected checked item preparation on the released plain reader's list: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", read: Read + "\nlet copied = items", source: "copied"),
            Caller("Bad", read: "let items = [1, 2]"),
            Caller("Bad", read: Read.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Caller("Bad", prepare: guard.Replace("item == message.decline", "identity(item) == message.decline", StringComparison.Ordinal)),
            Caller("Bad", prepare: settings.Replace("if item", "if identity(item)", StringComparison.Ordinal), writer: adjustedWriter),
            Caller("Bad", writer: "()"),
            Caller("Bad", source: "[message.first, message.second]"),
            Caller("Bad", additional: Read.Replace("let items", "let next", StringComparison.Ordinal) + "\n" + Batch(Outside, "next")),
            Caller("Bad", result: "await Invoke<Worker>(message with { first = 0 })"),
            Caller("Bad").Replace("await finish(2, message)", "await finish(2, message with { first = 0 })", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(Module, path, rejected);

        const string checks = """
            await Accept(handle, Request(first: 2, second: 80, decline: 7));
            if (name != names[1])
            {
                await Refuse(handle, Request(second: 80, decline: 3, writerOpen: 0, writerCleanup: 1));
                await Refuse(handle, Request(first: 2, second: 80, decline: 80));
                await Reject<OverflowException>(handle, Request(first: 2, second: 80, decline: 80, writerCleanup: 1));
                await Reject<OverflowException>(handle, Request(second: 80, decline: 3, readCleanup: 1, writerOpen: 0));
            }
            if (name != names[0])
            {
                await Reject<DivideByZeroException>(handle, Request(first: -1));
                await Reject<DivideByZeroException>(handle, Request(second: -1));
                await Reject<OverflowException>(handle, Request(second: -1, writerCleanup: 1));
            }
            """;
        await AssertGeneratedExecution(compiled, path,
            ["GuardedPlainReader", "PreparedPlainReader", "GuardedPreparedPlainReader"], checks);
    }

    [Fact]
    public async Task HelperPreparesItemsInAnOptionalPlainReaderBatch()
    {
        const string path = "helper-optional-plain-reader-preparation.ds";
        const string requiredResource = """

            resource RequiredReader(seed: int) {
                async read(): Result<List<int>, string> { Success([await later(seed), 3]) }
                async release(): Unit {
                    let released = await later(0)
                    ()
                }
            }
            fn openRequiredReader(divisor: int): RequiredReader { RequiredReader(2 / divisor) }
            """;
        const string required = """
            let requiredOutcome = using reader = openRequiredReader(if message.second == 83 { 0 } else { 1 }) { await reader.read() }
            let requiredItems = requiredOutcome?
            for item in requiredItems {
                (using writer = openWriter(if message.second == 84 { 0 } else { 1 }, 0) { await writer.put(item, 0) })?
            }
            """;
        const string guard = """
            let refuse = message.second == 80 && item == message.decline
            if refuse { return Error("writer declined") } else { () }
            """;
        const string settings = "let divisor = if item < 0 { 0 } else { message.writerOpen }";
        const string preparedWriter = "(using writer = openWriter(divisor, message.writerCleanup) { " + Write + " })?";
        const string combined = guard + "\n" + settings;

        static string Caller(string name, bool optionalFirst = false, bool inThen = true,
            string read = Read, string prepare = combined, string writer = preparedWriter,
            string source = "items", bool bothOptional = false)
        {
            var plain = $"{read}\nfor item in {source} {{\n{prepare}\n{writer}\n}}";
            var optional = inThen ? "if message.first != 4 {\n" + plain + "\n} else { () }"
                : "if message.first == 4 { () } else {\n" + plain + "\n}";
            var other = bothOptional ? "if message.second == 8 {\n" + required + "\n} else { () }" : required;
            var stages = optionalFirst ? optional + "\n" + other : other + "\n" + optional;
            return $$"""

                actor {{name}} {
                    async finish(marker: int, message: Request): Result<int, string> {
                        {{stages}}
                        {{Invoke}}
                    }
                    Handle(message: Request): Result<int, string> { await finish(2, message) }
                }
                """;
        }

        var module = Module + requiredResource;
        var controls = DSharpCompiler.Compile(module + Caller("PlainFirst", optionalFirst: true, prepare: "", writer: Outside) +
            Caller("PlainSecond", prepare: "", writer: Outside), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected unprepared optional plain reader controls: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("GuardedFirst", optionalFirst: true, prepare: guard, writer: Outside) +
            Caller("PreparedFirst", optionalFirst: true, inThen: false, prepare: settings) +
            Caller("CombinedSecondThen") + Caller("CombinedSecondElse", inThen: false), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected per-item preparation after a plain reader releases inside either arm: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", read: Read + "\nlet copied = items", source: "copied"),
            Caller("Bad", read: "let items = [1, 2]"),
            Caller("Bad", source: "requiredItems"),
            Caller("Bad", prepare: combined.Replace("item == message.decline", "identity(item) == message.decline", StringComparison.Ordinal)),
            Caller("Bad", prepare: combined.Replace("if item < 0", "if identity(item) < 0", StringComparison.Ordinal)),
            Caller("Bad", read: Read.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Caller("Bad", writer: "()"),
            Caller("Bad", optionalFirst: true, bothOptional: true),
            Caller("Bad").Replace(Invoke, "await Invoke<Worker>(message with { first = 0 })", StringComparison.Ordinal),
            Caller("Bad").Replace("await finish(2, message)", "await finish(2, message with { first = 0 })", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);
        var escaped = DSharpCompiler.Compile(module + Caller("Escaped").Replace(Invoke,
            "let escaped = items\n" + Invoke, StringComparison.Ordinal), path);
        Assert.True(escaped.CSharp is null && escaped.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2007" && diagnostic.Path == path),
            $"Expected the plain reader's list to stay within the optional arm: {string.Join("; ", escaped.Diagnostics)}");

        const string checks = """
            await Accept(handle, Request(first: 4, readOpen: 0, readCleanup: 1, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 4, second: 83, readOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 4, second: 84, readOpen: 0));
            if (name == names[0] || name == names[1])
                await Reject<OverflowException>(handle, Request(second: 83, readCleanup: 1));
            else
                await Reject<DivideByZeroException>(handle, Request(second: 83, readCleanup: 1));
            if (name != names[1])
            {
                await Refuse(handle, Request(second: 80, decline: 3, writerOpen: 0, writerCleanup: 1));
                await Reject<OverflowException>(handle, Request(second: 80, decline: 3, readCleanup: 1, writerOpen: 0));
            }
            if (name != names[0])
                await Reject<DivideByZeroException>(handle, Request(first: -1));
            """;
        await AssertGeneratedExecution(compiled, path, ["GuardedFirst", "PreparedFirst", "CombinedSecondThen", "CombinedSecondElse"], checks);
    }

    [Fact]
    public async Task HelperUsesPlainArmSettings()
    {
        const string path = "helper-plain-arm-settings.ds";
        const string resource = """

            resource RequiredReader(seed: int) {
                async read(): Result<List<int>, string> { Success([await later(seed), 3]) }
                async release(): Unit {
                    let released = await later(0)
                    ()
                }
            }
            fn openRequiredReader(divisor: int): RequiredReader { RequiredReader(2 / divisor) }
            """;
        const string required = """
            let outcome = using reader = openRequiredReader(if message.second == 83 { 0 } else { 1 }) { await reader.read() }
            let needed = outcome?
            for item in needed {
                (using writer = openWriter(if message.second == 84 { 0 } else { 1 }, 0) { await writer.put(item, 0) })?
            }
            """;
        const string settings = """
            let opening = if marker == 2 && message.second == 81 { 0 } else { message.readOpen }
            let cleanup = if message.second == 82 { 1 } else { message.readCleanup }
            """;
        const string configured = "let items = using reader = openReader(opening, cleanup) { await reader.read(message.first, message.second) }";
        const string inline = "let items = using reader = openReader(if marker == 2 && message.second == 81 { 0 } else { message.readOpen }, " +
            "if message.second == 82 { 1 } else { message.readCleanup }) { await reader.read(message.first, message.second) }";
        const string prepared = """
            let refuse = message.second == 80 && item == message.decline
            if refuse { return Error("writer declined") } else { () }
            let divisor = if item < 0 { 0 } else { message.writerOpen }
            """ + "\n(using writer = openWriter(divisor, message.writerCleanup) { " + Write + " })?";

        static string Caller(string name, bool first = false, bool then = true,
            string setup = settings, string read = configured, string source = "items", string writer = prepared)
        {
            var batch = setup + "\n" + read + "\n" + Batch(writer, source);
            var optional = then ? "if message.first != 4 {\n" + batch + "\n} else { () }"
                : "if message.first == 4 { () } else {\n" + batch + "\n}";
            var stages = first ? optional + "\n" + required : required + "\n" + optional;
            return $$"""

                actor {{name}} {
                    async finish(marker: int, message: Request): Result<int, string> {
                        {{stages}}
                        {{Invoke}}
                    }
                    Handle(message: Request): Result<int, string> { await finish(2, message) }
                }
                """;
        }

        var module = Module + resource;
        var controls = DSharpCompiler.Compile(module + Caller("InlineFirst", first: true, setup: "", read: inline) +
            Caller("InlineSecond", then: false, setup: "", read: inline), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected inline acquisition controls: {string.Join("; ", controls.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(module + Caller("FirstThen", first: true) +
            Caller("FirstElse", first: true, then: false) + Caller("SecondThen") + Caller("SecondElse", then: false), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected checked settings before each plain reader: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", setup: settings.Replace("message.readOpen", "identity(message.readOpen)", StringComparison.Ordinal)),
            Caller("Bad", read: configured + "\nlet copied = items", source: "copied"),
            Caller("Bad", source: "needed"),
            Caller("Bad", read: configured.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            Caller("Bad", writer: "()"),
            Caller("Bad").Replace(Invoke, "await Invoke<Worker>(message with { first = 0 })", StringComparison.Ordinal)
        ];
        AssertOwnershipErrors(module, path, rejected);
        var escaped = DSharpCompiler.Compile(module + Caller("Escaped").Replace(Invoke,
            "let escaped = opening\n" + Invoke, StringComparison.Ordinal), path);
        Assert.True(escaped.CSharp is null && escaped.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2007" && diagnostic.Path == path),
            $"Expected the acquisition settings to stay inside their arm: {string.Join("; ", escaped.Diagnostics)}");

        const string checks = """
            await Accept(handle, Request(first: 4, second: 81, readCleanup: 1, writerOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 4, second: 83, readOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(first: 4, second: 84, readOpen: 0));
            await Reject<DivideByZeroException>(handle, Request(second: 81, readCleanup: 1));
            await Reject<OverflowException>(handle, Request(second: 82, writerOpen: 0));
            await Refuse(handle, Request(second: 80, decline: 3, writerOpen: 0, writerCleanup: 1));
            await Reject<OverflowException>(handle, Request(second: 80, decline: 3, readCleanup: 1, writerOpen: 0));
            """;
        await AssertGeneratedExecution(compiled, path, ["FirstThen", "FirstElse", "SecondThen", "SecondElse"], checks);
    }

    private static void AssertOwnershipErrors(string module, string path, string[] rejected)
    {
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(module + source, path);
            Assert.True(result.CSharp is null && result.Diagnostics.Any(diagnostic =>
                diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership diagnostic: {source}{Environment.NewLine}{string.Join("; ", result.Diagnostics)}");
        }
    }

    private static Task AssertGeneratedExecution(Compilation compiled, string path, params string[] actorNames) =>
        AssertGeneratedExecution(compiled, path, actorNames, string.Empty);

    private static async Task AssertGeneratedExecution(Compilation compiled, string path, string[] actorNames,
        string additionalCheck)
    {
        var callers = actorNames.Select(name =>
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
                Host.Replace("CALLER_METHODS", names, StringComparison.Ordinal)
                    .Replace("ADDITIONAL_CHECK", additionalCheck, StringComparison.Ordinal));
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
            Assert.Contains("Batch writer released result passed", output);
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
            throw new TimeoutException("Generated batch writer released result host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated batch writer released result host failed: {output}");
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
            static object Call(string method, params object[] values) => Find(method).Invoke(null, values)!;
            static object Request(int first = 3, int second = 5, int decline = -1,
                int readOpen = 1, int readCleanup = 0, int writerOpen = 1, int writerCleanup = 0) =>
                Call("request", first, second, decline, readOpen, readCleanup, writerOpen, writerCleanup);
            static Task Start(MethodInfo handle, object request, Dispatcher dispatcher) =>
                (Task)handle.Invoke(null, [dispatcher, request])!;
            static object Result(Task task) => task.GetType().GetProperty("Result")!.GetValue(task)!;
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static async Task Main()
            {
                string[] names = [CALLER_METHODS];
                foreach (var name in names)
                {
                    var handle = Find(name);
                    await Accept(handle, Request());
                    await Accept(handle, Request(readOpen: 99, writerOpen: 0, writerCleanup: 1));

                    await Refuse(handle, Request(second: 0, decline: 3));
                    await Refuse(handle, Request(decline: 5));

                    await Reject<DivideByZeroException>(handle, Request(readOpen: 0, readCleanup: 1));
                    await Reject<OverflowException>(handle, Request(readCleanup: 1, writerOpen: 0));
                    await Reject<DivideByZeroException>(handle, Request(writerOpen: 0, writerCleanup: 1));
                    await Reject<OverflowException>(handle, Request(decline: 3, writerCleanup: 1));
                    await Reject<OverflowException>(handle, Request(first: 0, writerCleanup: 1));
                    await Reject<DivideByZeroException>(handle, Request(second: 0));
                    ADDITIONAL_CHECK
                }
                Console.WriteLine("Batch writer released result passed");
            }

            static async Task Refuse(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var task = Start(handle, request, dispatcher);
                await task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("declined", Result(task)),
                    "writer refusal must propagate after release and prevent Invoke");
            }

            static async Task Accept(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await dispatcher.Entered.Task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 1 && !pending.IsCompleted, "the Handle must await one Invoke");
                var reply = Call("reply");
                dispatcher.Reply.SetResult(reply);
                await pending.WaitAsync(Timeout);
                Require(ReferenceEquals(Result(pending), reply), "Invoke must forward the exact result");
            }

            static async Task Reject<T>(MethodInfo handle, object request) where T : Exception
            {
                var dispatcher = new Dispatcher(request);
                try { await Start(handle, request, dispatcher).WaitAsync(Timeout); throw new Exception("expected a resource fault"); }
                catch (T) { }
                Require(dispatcher.Calls == 0, "a resource fault must prevent Invoke");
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
