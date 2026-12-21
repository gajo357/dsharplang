using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class PlainReaderPreparationTests
{
    private const string Module = """
        module Demo
        type Request { first: int
            second: int
            readOpen: int
            readCleanup: int
            writerOpen: int
            writerCleanup: int
            decline: int }
        fn request(first: int, second: int, readOpen: int, readCleanup: int,
            writerOpen: int, writerCleanup: int, decline: int): Request {
            Request { first = first
                second = second
                readOpen = readOpen
                readCleanup = readCleanup
                writerOpen = writerOpen
                writerCleanup = writerCleanup
                decline = decline }
        }
        fn identity(value: int): int { value }
        fn reply(): Result<int, string> { Success(42) }
        fn declined(result: Result<int, string>): bool {
            match result {
                Success(_) => false
                Error(reason) => reason == "item refused"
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
            async put(item: int): Result<Unit, string> {
                let checked = seed / await later(item)
                Success()
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openReader(divisor: int, cleanup: int): Reader { Reader(84 / divisor, cleanup) }
        fn openWriter(divisor: int, cleanup: int): Writer { Writer(84 / divisor, cleanup) }
        actor Worker { Handle(message: Request): Result<int, string> { Success(message.first) } }
        type OutputRequest { items: List<int> }
        actor OutputWorker { Handle(message: OutputRequest): Result<int, string> { Success(42) } }
        """;

    private const string Settings = """
        let opening = if marker == 2 && message.second == 83 { 0 } else { message.readOpen }
        let cleanup = if message.second == 82 { 1 } else { message.readCleanup }
        """;
    private const string Read = "let items = using reader = openReader(opening, cleanup) { await reader.read(message.first, message.second) }";
    private const string Prepare = """
        let refuse = message.second == 80 && item == message.decline
        if refuse { return Error("item refused") } else { () }
        let divisor = if item < 0 { 0 } else { message.writerOpen }
        """;
    private const string Write = "(using writer = openWriter(divisor, message.writerCleanup) { await writer.put(item) })?";
    private const string Invoke = "await Invoke<Worker>(message)";

    private static string Source(string settings = Settings, string read = Read, string source = "items",
        string prepare = Prepare, string writer = Write, string result = Invoke) => Module + $$"""

        actor Caller {
            async finish(marker: int, message: Request): Result<int, string> {
                {{settings}}
                {{read}}
                for item in {{source}} {
                    {{prepare}}
                    {{writer}}
                }
                {{result}}
            }
            Handle(message: Request): Result<int, string> { await finish(2, message) }
        }
        """;

    [Fact]
    public async Task HelperPreparesAcquisitionSettingsBeforeItsPlainReader()
    {
        const string path = "helper-leading-plain-reader-settings.ds";
        var inline = Read.Replace("opening, cleanup",
            "if marker == 2 && message.second == 83 { 0 } else { message.readOpen }, if message.second == 82 { 1 } else { message.readCleanup }",
            StringComparison.Ordinal);
        var control = DSharpCompiler.Compile(Source(settings: "", read: inline), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0, string.Join("; ", control.Diagnostics));

        var compiled = DSharpCompiler.Compile(Source(), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected a prepared plain reader and its writer loop: {string.Join("; ", compiled.Diagnostics)}");
        var typed = DSharpCompiler.Compile(Source(result: "await Invoke<OutputWorker>(OutputRequest { items = items })"), path);
        Assert.True(typed.CSharp is not null && typed.Diagnostics.Count == 0, string.Join("; ", typed.Diagnostics));

        (string Source, string Code)[] rejected =
        [
            (Source(settings: Settings.Replace("message.readOpen", "identity(message.readOpen)", StringComparison.Ordinal)), "DS2047"),
            (Source(settings: "let opening = 2147483647 + message.first\nlet cleanup = message.readCleanup"), "DS2047"),
            (Source(settings: Settings.Replace("message.readOpen", "item", StringComparison.Ordinal)), "DS2007"),
            (Source(read: Read + "\nlet copied = items", source: "copied"), "DS2047"),
            (Source(source: "[message.first, message.second]"), "DS2047"),
            (Source(read: "let items = [1, 2]"), "DS2047"),
            (Source(read: Read.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)), "DS2047"),
            (Source(writer: "()"), "DS2047"),
            (Source(result: "await Invoke<Worker>(message with { first = 0 })"), "DS2047")
        ];
        foreach (var (source, code) in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code}: {string.Join("; ", result.Diagnostics)}");
        }

        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
        Assert.True(caller.RequiresDispatcher);
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-helper-leading-plain-reader-settings-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal));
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
            Assert.Contains("Prepared plain reader passed", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task HelperPreparesPlainSecondBatch()
    {
        const string path = "helper-required-plain-second-reader.ds";
        const string firstReader = """
            resource FirstReader(seed: int, cleanup: int) {
                async read(): Result<List<int>, string> { Success([await later(seed), 3]) }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openFirstReader(divisor: int, cleanup: int): FirstReader { FirstReader(2 / divisor, cleanup) }
            """;
        const string firstBatch = """
            let firstOutcome = using reader = openFirstReader(if message.second == 84 { 0 } else { 1 }, if message.second == 85 { 1 } else { 0 }) { await reader.read() }
            let firstItems = firstOutcome?
            for item in firstItems {
                (using writer = openWriter(if message.second == 86 { 0 } else { 1 }, 0) { await writer.put(item) })?
            }
            """;
        string WithFirst(string first = firstBatch, string settings = Settings, string read = Read,
            string source = "items", string prepare = Prepare, string writer = Write, string result = Invoke) =>
            Source(first + "\n" + settings, read, source, prepare, writer, result)
                .Replace("actor Caller {", firstReader + "\nactor Caller {", StringComparison.Ordinal);

        var control = DSharpCompiler.Compile(WithFirst(prepare: "",
            writer: Write.Replace("divisor", "message.writerOpen", StringComparison.Ordinal)), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0,
            $"Expected the unprepared second-reader control: {string.Join("; ", control.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(WithFirst(), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected checked preparation from the second plain reader: {string.Join("; ", compiled.Diagnostics)}");
        var typed = DSharpCompiler.Compile(WithFirst(result: "await Invoke<OutputWorker>(OutputRequest { items = items })"), path);
        Assert.True(typed.CSharp is not null && typed.Diagnostics.Count == 0,
            $"Expected the existing distinct typed request: {string.Join("; ", typed.Diagnostics)}");

        string[] rejected =
        [
            WithFirst(first: firstBatch.Replace("let firstItems = firstOutcome?",
                "let copied = firstOutcome\nlet firstItems = copied?", StringComparison.Ordinal)),
            WithFirst(source: "firstItems"),
            WithFirst(read: Read + "\nlet copied = items", source: "copied"),
            WithFirst(settings: Settings.Replace("message.readOpen", "identity(message.readOpen)", StringComparison.Ordinal)),
            WithFirst(read: Read.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            WithFirst(writer: "()"),
            WithFirst(result: "await Invoke<Worker>(message with { first = 0 })")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership failure: {string.Join("; ", result.Diagnostics)}");
        }

        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
        Assert.True(caller.RequiresDispatcher);
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string additionalChecks = """
            await Reject<DivideByZeroException>(Request(second: 84, readCleanup: 1));
            await Reject<OverflowException>(Request(second: 85, readOpen: 0));
            await Reject<DivideByZeroException>(Request(second: 86, readCleanup: 1));
            """;
        var directory = Directory.CreateTempSubdirectory("dsharp-helper-required-plain-second-reader-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                    .Replace(completion, additionalChecks + "\n" + completion, StringComparison.Ordinal));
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
            Assert.Contains("Prepared plain reader passed", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task HelperPreparesRequiredPlainBatchAfterOptionalFirst()
    {
        const string path = "helper-required-reader-after-optional.ds";
        const string firstBatch = """
            let firstItems = using reader = openReader(if message.second == 84 { 0 } else { 1 }, if message.second == 85 { 1 } else { 0 }) { await reader.read(2, 3) }
            for item in firstItems {
                (using writer = openWriter(if message.second == 86 { 0 } else { 1 }, 0) { await writer.put(item) })?
            }
            """;
        string WithOptionalFirst(bool inThen = true, string settings = Settings, string read = Read, string source = "items",
            string prepare = Prepare, string writer = Write, string result = Invoke)
        {
            var optional = inThen ? "if message.first != 4 {\n" + firstBatch + "\n} else { () }"
                : "if message.first == 4 { () } else {\n" + firstBatch + "\n}";
            return Source(optional + "\n" + settings, read, source, prepare, writer, result);
        }

        var control = DSharpCompiler.Compile(WithOptionalFirst(prepare: "",
            writer: Write.Replace("divisor", "message.writerOpen", StringComparison.Ordinal)), path);
        Assert.True(control.CSharp is not null, string.Join("; ", control.Diagnostics));
        var compiled = DSharpCompiler.Compile(WithOptionalFirst(), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected preparation from the required plain reader: {string.Join("; ", compiled.Diagnostics)}");
        var alternate = DSharpCompiler.Compile(WithOptionalFirst(inThen: false,
            result: "await Invoke<OutputWorker>(OutputRequest { items = items })"), path);
        Assert.True(alternate.CSharp is not null && alternate.Diagnostics.Count == 0, string.Join("; ", alternate.Diagnostics));

        (string Source, string Code)[] rejected =
        [
            (WithOptionalFirst(source: "firstItems"), "DS2007"),
            (WithOptionalFirst(source: "[message.first, message.second]"), "DS2047"),
            (WithOptionalFirst(read: Read + "\nlet copied = items", source: "copied"), "DS2047"),
            (WithOptionalFirst(settings: Settings.Replace("message.readOpen", "identity(message.readOpen)", StringComparison.Ordinal)), "DS2047"),
            (WithOptionalFirst(read: Read.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)), "DS2047"),
            (WithOptionalFirst(writer: "()"), "DS2047"),
            (WithOptionalFirst(result: "await Invoke<Worker>(message with { first = 0 })"), "DS2047")
        ];
        foreach (var (source, code) in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code}: {string.Join("; ", result.Diagnostics)}");
        }

        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
        Assert.True(caller.RequiresDispatcher);
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string additionalChecks = """
            await Accept(Request(first: 4, second: 84));
            await Accept(Request(first: 4, second: 85));
            await Accept(Request(first: 4, second: 86));
            await Reject<DivideByZeroException>(Request(first: 4, second: 83, readCleanup: 1));
            await Reject<DivideByZeroException>(Request(second: 84, readCleanup: 1));
            await Reject<OverflowException>(Request(second: 85, readOpen: 0));
            await Reject<DivideByZeroException>(Request(second: 86, readCleanup: 1));
            """;
        var directory = Directory.CreateTempSubdirectory("dsharp-helper-required-reader-after-optional-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                    .Replace(completion, additionalChecks + "\n" + completion, StringComparison.Ordinal));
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
            Assert.Contains("Prepared plain reader passed", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task HelperPreparesPlainSecondAfterSelection()
    {
        const string path = "helper-required-reader-after-selection.ds";
        const string firstReader = """
            type FirstPage { items: List<int>
                special: bool }
            resource FirstReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<FirstPage, string> {
                    Success(FirstPage { items = [await later(first), second]
                        special = seed == 42 })
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openFirstReader(divisor: int, cleanup: int): FirstReader { FirstReader(84 / divisor, cleanup) }
            """;
        const string primary = "using reader = openFirstReader(if message.second == 84 { 0 } else { 1 }, if message.second == 85 { 1 } else { 0 }) { await reader.read(2, 3) }";
        const string alternate = "using reader = openFirstReader(if message.first == 74 { 0 } else { 2 }, 0) { await reader.read(3, 2) }";
        const string conditional = "if message.second == 73 || message.second == 87 { " + alternate + " } else { " + primary + " }";
        var matched = $$"""
            match message.second {
                value when value == 73 || value == 87 => {{alternate}}
                _ => {{primary}}
            }
            """;
        const string firstWriter = """
            for item in firstPage.items {
                (using writer = openWriter(if message.second == 86 { 0 } else { 1 }, 0) { await writer.put(item) })?
            }
            """;
        var settings = Settings.Replace("message.second == 83",
            "(message.second == 83 || firstPage.special && message.second == 87)", StringComparison.Ordinal);
        string AfterSelection(string selection = conditional, string read = Read, string source = "items",
            string prepare = Prepare, string writer = Write, string result = Invoke) =>
            Source("let firstPage = (" + selection + ")?\n" + firstWriter + "\n" + settings, read, source, prepare, writer, result)
                .Replace("actor Caller {", firstReader + "\nactor Caller {", StringComparison.Ordinal);

        var control = DSharpCompiler.Compile(AfterSelection(prepare: "",
            writer: Write.Replace("divisor", "message.writerOpen", StringComparison.Ordinal)), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0,
            $"Expected the unprepared second-reader control: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(AfterSelection(), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected checked preparation after inline reader selection: {string.Join("; ", compiled.Diagnostics)}");
        var typed = DSharpCompiler.Compile(AfterSelection(matched,
            result: "await Invoke<OutputWorker>(OutputRequest { items = items })"), path);
        Assert.True(typed.CSharp is not null && typed.Diagnostics.Count == 0,
            $"Expected the match-selected reader and distinct typed request: {string.Join("; ", typed.Diagnostics)}");

        string[] rejected =
        [
            AfterSelection(conditional.Replace("message.second == 73", "identity(message.second) == 73", StringComparison.Ordinal)),
            AfterSelection(matched.Replace("when value ==", "when identity(value) ==", StringComparison.Ordinal)),
            AfterSelection(source: "firstPage.items"),
            AfterSelection(read: Read + "\nlet copied = items", source: "copied"),
            AfterSelection(read: Read.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            AfterSelection(writer: "()"),
            AfterSelection(result: "await Invoke<Worker>(message with { first = 0 })")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership failure: {string.Join("; ", result.Diagnostics)}");
        }

        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
        Assert.True(caller.RequiresDispatcher);
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string additionalChecks = """
            await Accept(Request(second: 73));
            await Reject<DivideByZeroException>(Request(second: 87, readCleanup: 1));
            await Reject<DivideByZeroException>(Request(first: 74, second: 73, readCleanup: 1));
            await Reject<DivideByZeroException>(Request(second: 84, readCleanup: 1));
            await Reject<OverflowException>(Request(second: 85, readOpen: 0));
            await Reject<DivideByZeroException>(Request(second: 86, readCleanup: 1));
            """;
        var directory = Directory.CreateTempSubdirectory("dsharp-helper-required-reader-after-selection-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                    .Replace(completion, additionalChecks + "\n" + completion, StringComparison.Ordinal));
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
            Assert.Contains("Prepared plain reader passed", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task HelperPreparesSecondOfTwoPlainReaders()
    {
        const string path = "helper-two-plain-readers.ds";
        const string firstReader = """
            type FirstPage { items: List<int>
                special: bool }
            resource FirstReader(seed: int, cleanup: int) {
                async read(): FirstPage {
                    FirstPage { items = [await later(2), 3]
                        special = seed == 42 }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openFirstReader(divisor: int, cleanup: int): FirstReader { FirstReader(84 / divisor, cleanup) }
            """;
        const string firstRead = """
            let firstPage = using reader = openFirstReader(if message.second == 84 { 0 } else { 2 }, if message.second == 85 { 1 } else { 0 }) { await reader.read() }
            """;
        const string firstLoop = """
            for item in firstPage.items {
                (using writer = openWriter(if message.second == 86 { 0 } else { 1 }, 0) { await writer.put(item) })?
            }
            """;
        var settings = Settings.Replace("message.second == 83",
            "(message.second == 83 || firstPage.special && message.second == 87)", StringComparison.Ordinal);
        string TwoReaders(string first = firstRead, string firstWriter = firstLoop, string read = Read,
            string source = "items", string prepare = Prepare, string writer = Write, string result = Invoke) =>
            Source(first + "\n" + firstWriter + "\n" + settings, read, source, prepare, writer, result)
                .Replace("actor Caller {", firstReader + "\nactor Caller {", StringComparison.Ordinal);

        var control = DSharpCompiler.Compile(TwoReaders(prepare: "",
            writer: Write.Replace("divisor", "message.writerOpen", StringComparison.Ordinal)), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0, string.Join("; ", control.Diagnostics));
        var compiled = DSharpCompiler.Compile(TwoReaders(), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected preparation from the second plain reader: {string.Join("; ", compiled.Diagnostics)}");
        var typed = DSharpCompiler.Compile(TwoReaders(result: "await Invoke<OutputWorker>(OutputRequest { items = items })"), path);
        Assert.True(typed.CSharp is not null && typed.Diagnostics.Count == 0, string.Join("; ", typed.Diagnostics));

        string[] rejected =
        [
            TwoReaders(firstWriter: "let copy = firstPage.items\n" + firstLoop.Replace("firstPage.items", "copy", StringComparison.Ordinal)),
            TwoReaders(source: "firstPage.items"),
            TwoReaders(read: Read + "\nlet copied = items", source: "copied"),
            TwoReaders(read: Read.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            TwoReaders(writer: "()"),
            TwoReaders(result: "await Invoke<Worker>(message with { first = 0 })")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership failure: {string.Join("; ", result.Diagnostics)}");
        }

        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
        Assert.True(caller.RequiresDispatcher);
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string firstBatchChecks = """
            await Reject<DivideByZeroException>(Request(second: 84, readCleanup: 1));
            await Reject<OverflowException>(Request(second: 85, readOpen: 0));
            await Reject<DivideByZeroException>(Request(second: 86, readCleanup: 1));
            await Reject<DivideByZeroException>(Request(second: 87, readCleanup: 1));
            """;
        var directory = Directory.CreateTempSubdirectory("dsharp-helper-two-plain-readers-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                    .Replace(completion, firstBatchChecks + "\n" + completion, StringComparison.Ordinal));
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
            Assert.Contains("Prepared plain reader passed", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task HelperPreparesPlainAfterFixedResult()
    {
        const string path = "helper-plain-after-fixed-result.ds";
        const string firstReader = """
            type FirstPage { items: List<int>
                special: bool }
            resource FirstReader(seed: int, cleanup: int) {
                async read(): Result<FirstPage, string> {
                    if seed < 0 { Error("first reader refused") }
                    else {
                        Success(FirstPage { items = [await later(2), 3]
                            special = seed == 42 })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openFirstReader(divisor: int, cleanup: int): FirstReader { FirstReader(84 / divisor, cleanup) }
            fn firstReadRefused(result: Result<int, string>): bool {
                match result {
                    Success(_) => false
                    Error(reason) => reason == "first reader refused"
                }
            }
            """;
        const string firstRead = """
            let firstPage = (using reader = openFirstReader(if message.second == 84 { 0 } else { if message.second == 88 || message.second == 89 { message.first } else { 2 } }, if message.second == 85 || message.second == 89 { 1 } else { 0 }) { await reader.read() })?
            """;
        const string firstLoop = """
            for item in firstPage.items {
                (using writer = openWriter(if message.second == 86 { 0 } else { 1 }, 0) { await writer.put(item) })?
            }
            """;
        var settings = Settings.Replace("message.second == 83",
            "(message.second == 83 || firstPage.special && message.second == 87)", StringComparison.Ordinal);
        string AfterFixedResult(string first = firstRead, string read = Read, string source = "items",
            string prepare = Prepare, string writer = Write, string result = Invoke) =>
            Source(first + "\n" + firstLoop + "\n" + settings, read, source, prepare, writer, result)
                .Replace("actor Caller {", firstReader + "\nactor Caller {", StringComparison.Ordinal);

        var control = DSharpCompiler.Compile(AfterFixedResult(prepare: "",
            writer: Write.Replace("divisor", "message.writerOpen", StringComparison.Ordinal)), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0, string.Join("; ", control.Diagnostics));
        var compiled = DSharpCompiler.Compile(AfterFixedResult(), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected checked preparation after a fixed reader Result: {string.Join("; ", compiled.Diagnostics)}");
        var typed = DSharpCompiler.Compile(AfterFixedResult(result: "await Invoke<OutputWorker>(OutputRequest { items = items })"), path);
        Assert.True(typed.CSharp is not null && typed.Diagnostics.Count == 0, string.Join("; ", typed.Diagnostics));

        var copiedResult = firstRead.Replace("let firstPage = (using", "let firstOutcome = using", StringComparison.Ordinal)
            .Replace("})?", "}\nlet copied = firstOutcome\nlet firstPage = copied?", StringComparison.Ordinal);
        string[] rejected =
        [
            AfterFixedResult(first: copiedResult),
            AfterFixedResult(source: "firstPage.items"),
            AfterFixedResult(read: Read + "\nlet copied = items", source: "copied"),
            AfterFixedResult(read: Read.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            AfterFixedResult(writer: "()"),
            AfterFixedResult(result: "await Invoke<Worker>(message with { first = 0 })")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership failure: {string.Join("; ", result.Diagnostics)}");
        }

        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
        Assert.True(caller.RequiresDispatcher);
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string firstBatchChecks = """
            await Reject<DivideByZeroException>(Request(second: 84, readCleanup: 1));
            await Reject<OverflowException>(Request(second: 85, readOpen: 0));
            await Reject<DivideByZeroException>(Request(second: 86, readCleanup: 1));
            await Reject<DivideByZeroException>(Request(second: 87, readCleanup: 1));
            await Reject<OverflowException>(Request(first: -2, second: 89, readOpen: 0));

            var firstRefusal = Request(first: -2, second: 88, readOpen: 0, writerOpen: 0);
            var firstDispatcher = new Dispatcher(firstRefusal);
            var firstResult = Start(firstRefusal, firstDispatcher);
            await firstResult.WaitAsync(Timeout);
            Require(firstDispatcher.Calls == 0 && (bool)Call("firstReadRefused", Result(firstResult)),
                "The first reader must release and refuse before later acquisition or Invoke.");
            """;
        var directory = Directory.CreateTempSubdirectory("dsharp-helper-plain-after-fixed-result-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                    .Replace(completion, firstBatchChecks + "\n" + completion, StringComparison.Ordinal));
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
            Assert.Contains("Prepared plain reader passed", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task HelperPreparesFirstOfTwoBatches()
    {
        const string path = "helper-prepare-first-items.ds";
        const string firstReader = """
            type FirstPage { items: List<int>
                special: bool }
            resource FirstReader(seed: int, cleanup: int) {
                async page(): FirstPage {
                    FirstPage { items = [await later(2), 3]
                        special = seed == 42 }
                }
                async read(): Result<FirstPage, string> {
                    Success(FirstPage { items = [await later(2), 3]
                        special = seed == 42 })
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openFirstReader(divisor: int, cleanup: int): FirstReader { FirstReader(84 / divisor, cleanup) }
            """;
        const string firstScope = "using reader = openFirstReader(if message.second == 84 { 0 } else { 2 }, if message.second == 85 { 1 } else { 0 })";
        const string fixedReader = "let firstPage = (" + firstScope + " { await reader.read() })?";
        const string plainReader = "let firstPage = " + firstScope + " { await reader.page() }";
        const string firstLoop = """
            for item in firstPage.items {
                let divisor = if message.second == 86 && item == 2 { 0 } else { 1 }
                (using writer = openWriter(divisor, 0) { await writer.put(item) })?
            }
            """;
        var settings = Settings.Replace("message.second == 83",
            "(message.second == 83 || firstPage.special && message.second == 87)", StringComparison.Ordinal);
        string TwoBatches(string first = fixedReader, string firstWriter = firstLoop, string read = Read,
            string source = "items", string result = Invoke) =>
            Source(first + "\n" + firstWriter + "\n" + settings, read, source, result: result)
                .Replace("actor Caller {", firstReader + "\nactor Caller {", StringComparison.Ordinal);

        var control = DSharpCompiler.Compile(TwoBatches(firstWriter:
            "for item in firstPage.items { (using writer = openWriter(1, 0) { await writer.put(item) })? }"), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0, string.Join("; ", control.Diagnostics));
        var typed = DSharpCompiler.Compile(TwoBatches(first: plainReader,
            result: "await Invoke<OutputWorker>(OutputRequest { items = items })"), path);
        Assert.True(typed.CSharp is not null && typed.Diagnostics.Count == 0, string.Join("; ", typed.Diagnostics));

        string[] rejected =
        [
            TwoBatches(firstWriter: "let copy = firstPage.items\n" + firstLoop.Replace("firstPage.items", "copy", StringComparison.Ordinal)),
            TwoBatches(firstWriter: firstLoop.Replace("item == 2", "identity(item) == 2", StringComparison.Ordinal)),
            TwoBatches(firstWriter: firstLoop.Replace("let divisor",
                "if item == 2 { return Error(\"item refused\") } else { () }\nlet divisor", StringComparison.Ordinal)),
            TwoBatches(source: "firstPage.items"),
            TwoBatches(read: Read + "\nlet copied = items", source: "copied"),
            TwoBatches(read: Read.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            TwoBatches(result: "await Invoke<Worker>(message with { first = 0 })")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership failure: {string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string firstBatchChecks = """
            await Reject<DivideByZeroException>(Request(second: 84, readCleanup: 1));
            await Reject<OverflowException>(Request(second: 85, readOpen: 0));
            await Reject<DivideByZeroException>(Request(second: 86, readCleanup: 1));
            await Reject<DivideByZeroException>(Request(second: 87, readCleanup: 1));
            """;
        foreach (var first in new[] { fixedReader, plainReader })
        {
            var compiled = DSharpCompiler.Compile(TwoBatches(first: first), path);
            Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
                $"Expected first writer preparation: {string.Join("; ", compiled.Diagnostics)}");
            var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
            Assert.True(caller.RequiresDispatcher);
            var directory = Directory.CreateTempSubdirectory("dsharp-helper-prepare-first-items-");
            try
            {
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                    Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                        .Replace(completion, firstBatchChecks + "\n" + completion, StringComparison.Ordinal));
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
                Assert.Contains("Prepared plain reader passed", output);
            }
            finally { directory.Delete(recursive: true); }
        }
    }

    [Fact]
    public async Task HelperSharesSettingsBeforeOptionalFirstBatch()
    {
        const string path = "helper-common-optional-settings.ds";
        const string resultReader = """
            resource ResultReader(seed: int, cleanup: int) {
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
            fn openResultReader(divisor: int, cleanup: int): ResultReader { ResultReader(84 / divisor, cleanup) }
            """;
        const string inlineRead = "let items = (using reader = openResultReader(opening, cleanup) { await reader.read(message.first, message.second) })?";
        const string requiredSettings = "let requiredOpen = if message.second == 83 { 0 } else { 1 }";
        const string requiredRead = "let needed = using reader = openReader(requiredOpen, 0) { await reader.read(2, 3) }";
        const string requiredWrite = "(using writer = openWriter(if message.second == 84 || message.second == 80 { 0 } else { 1 }, 0) { await writer.put(item) })?";
        var localSettings = Settings.Replace("message.second == 83", "message.second == 81", StringComparison.Ordinal);
        var common = "let perform = message.first != 4\n" + localSettings + "\n" + requiredSettings;

        string OptionalFirst(bool inThen, string read, string prefix, string condition = "perform",
            string armSettings = "", string afterArm = "", string source = "items",
            string other = "()", string result = Invoke)
        {
            var arm = $$"""
                {{armSettings}}
                {{read}}
                for item in {{source}} {
                    {{Prepare}}
                    {{Write}}
                }
                """;
            var selection = inThen ? $"if {condition} {{\n{arm}\n}} else {{\n{other}\n}}"
                : $"if !({condition}) {{\n{other}\n}} else {{\n{arm}\n}}";
            return Source(prefix + "\n" + selection + "\n" + afterArm, requiredRead,
                source: "needed", prepare: "", writer: requiredWrite, result: result)
                .Replace("actor Caller {", resultReader + "\nactor Caller {", StringComparison.Ordinal);
        }

        var control = DSharpCompiler.Compile(OptionalFirst(true, Read, "", condition: "message.first != 4",
            armSettings: localSettings, afterArm: requiredSettings), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0, string.Join("; ", control.Diagnostics));

        string[] rejected =
        [
            OptionalFirst(true, Read, common.Replace("message.readOpen", "identity(message.readOpen)", StringComparison.Ordinal)),
            OptionalFirst(false, inlineRead, common, condition: "identity(message.first) != 4"),
            OptionalFirst(true, Read + "\nlet copied = items", common, source: "copied"),
            OptionalFirst(true, "let items = [1, 2]", common),
            OptionalFirst(false, inlineRead.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal), common),
            OptionalFirst(true, Read, common,
                other: Read + "\nfor item in items {\n" + Prepare + "\n" + Write + "\n}"),
            OptionalFirst(true, Read, common, result: "await Invoke<Worker>(message with { first = 0 })")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership failure: {source}{Environment.NewLine}{string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string skippedChecks = """
            await Accept(Request(first: 4, second: 81, readCleanup: 1, writerOpen: 0));
            await Reject<DivideByZeroException>(Request(first: 4, second: 83, readOpen: 0));
            await Reject<DivideByZeroException>(Request(first: 4, second: 84, readOpen: 0));
            await Reject<OverflowException>(Request(second: 83, readCleanup: 1));
            """;
        foreach (var (inThen, read) in new[] { (true, Read), (false, inlineRead) })
        {
            var compiled = DSharpCompiler.Compile(OptionalFirst(inThen, read, common), path);
            Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
                $"Expected shared settings before checked optional ownership: {string.Join("; ", compiled.Diagnostics)}");
            var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
            var directory = Directory.CreateTempSubdirectory("dsharp-helper-common-optional-settings-");
            try
            {
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
                var host = Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                    .Replace("Request(second: 83, readCleanup: 1)", "Request(second: 81, readCleanup: 1)", StringComparison.Ordinal)
                    .Replace("await Accept(Request());", "await Accept(Request());\n" + skippedChecks, StringComparison.Ordinal);
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"), host);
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
                Assert.Contains("Prepared plain reader passed", output);
            }
            finally { directory.Delete(recursive: true); }
        }
    }

    [Fact]
    public async Task HelperSharesSettingsBeforeNamedFirstBatch()
    {
        const string path = "helper-prepared-named-first.ds";
        const string firstReader = """
            type FirstPage { items: List<int>
                special: bool }
            resource FirstReader(seed: int, cleanup: int, refuse: bool) {
                async read(first: int, second: int): Result<FirstPage, string> {
                    if refuse { Error("item refused") }
                    else { Success(FirstPage { items = [await later(first), second]
                        special = seed == 42 }) }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openFirstReader(divisor: int, cleanup: int, refuse: bool): FirstReader { FirstReader(84 / divisor, cleanup, refuse) }
            """;
        const string opening = "if marker == 2 && message.second == 84 { 0 } else { 2 }";
        const string cleanup = "if message.second == 85 || message.second == 89 { 1 } else { 0 }";
        const string setup = "let firstOpening = " + opening + "\nlet firstCleanup = " + cleanup +
            "\nlet secondOpening = if marker == 2 { message.readOpen } else { 0 }";
        const string firstScope = "using reader = openFirstReader(firstOpening, firstCleanup, message.second == 88 || message.second == 89) { await reader.read(2, 3) }";
        const string firstResult = "let outcome = " + firstScope + "\nlet firstPage = outcome?";
        const string firstLoop = """
            for item in firstPage.items {
                (using writer = openWriter(if message.second == 86 { 0 } else { 1 }, 0) { await writer.put(item) })?
            }
            """;
        var settings = Settings.Replace("message.second == 83",
            "(message.second == 83 || firstPage.special && message.second == 87)", StringComparison.Ordinal)
            .Replace("message.readOpen", "secondOpening", StringComparison.Ordinal);
        string WithNamedFirst(string shared = setup, string first = firstResult, string read = Read,
            string source = "items", string result = Invoke, string? secondSettings = null) =>
            Source(shared + "\n" + first + "\n" + firstLoop + "\n" + (secondSettings ?? settings), read, source, result: result)
                .Replace("actor Caller {", firstReader + "\nactor Caller {", StringComparison.Ordinal);

        var control = DSharpCompiler.Compile(WithNamedFirst(shared: "",
            first: firstResult.Replace("firstOpening, firstCleanup", opening + ", " + cleanup, StringComparison.Ordinal),
            secondSettings: settings.Replace("secondOpening", "message.readOpen", StringComparison.Ordinal)), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0, string.Join("; ", control.Diagnostics));
        var compiled = DSharpCompiler.Compile(WithNamedFirst(), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected shared settings for the named first batch: {string.Join("; ", compiled.Diagnostics)}");
        var selected = "let outcome = if message.second == 87 { " +
            firstScope.Replace("reader.read(2, 3)", "reader.read(3, 2)", StringComparison.Ordinal) +
            " } else { " + firstScope + " }\nlet firstPage = outcome?";
        var typed = DSharpCompiler.Compile(WithNamedFirst(first: selected,
            result: "await Invoke<OutputWorker>(OutputRequest { items = items })"), path);
        Assert.True(typed.CSharp is not null && typed.Diagnostics.Count == 0, string.Join("; ", typed.Diagnostics));

        string[] rejected =
        [
            WithNamedFirst(shared: setup.Replace("message.readOpen", "identity(message.readOpen)", StringComparison.Ordinal)),
            WithNamedFirst(first: firstResult.Replace("let firstPage = outcome?", "let copy = outcome\nlet firstPage = copy?", StringComparison.Ordinal)),
            WithNamedFirst(source: "firstPage.items"),
            WithNamedFirst(read: Read + "\nlet copied = items", source: "copied"),
            WithNamedFirst(read: Read.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            WithNamedFirst(result: "await Invoke<Worker>(message with { first = 0 })")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership failure: {string.Join("; ", result.Diagnostics)}");
        }

        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
        Assert.True(caller.RequiresDispatcher);
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string checks = """
            await Reject<DivideByZeroException>(Request(second: 84, readCleanup: 1));
            await Reject<OverflowException>(Request(second: 85, readOpen: 0));
            await Reject<DivideByZeroException>(Request(second: 86, readCleanup: 1));
            await Reject<DivideByZeroException>(Request(second: 87, readCleanup: 1));
            await Reject<OverflowException>(Request(second: 89, readOpen: 0));
            var firstRefusal = Request(second: 88, readOpen: 0);
            var early = new Dispatcher(firstRefusal);
            var firstTask = Start(firstRefusal, early);
            await firstTask.WaitAsync(Timeout);
            Require(early.Calls == 0 && (bool)Call("declined", Result(firstTask)),
                "The released first Result must stop the second acquisition and Invoke.");
            """;
        var directory = Directory.CreateTempSubdirectory("dsharp-helper-prepared-named-first-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                    .Replace(completion, checks + "\n" + completion, StringComparison.Ordinal));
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
            Assert.Contains("Prepared plain reader passed", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task HelperSharesSettingsBeforeSelectedFirstBatch()
    {
        const string path = "helper-prepared-selected-first.ds";
        const string selectedReader = """
            type SelectedPage { items: List<int>
                special: bool }
            resource SelectedReader(seed: int, cleanup: int, refuse: bool) {
                async read(first: int, second: int): Result<SelectedPage, string> {
                    if refuse { Error("item refused") }
                    else {
                        let values: List<int> = if seed == 0 { [] } else { [await later(first), second] }
                        Success(SelectedPage { items = values
                            special = first == 3 })
                    }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openSelectedReader(divisor: int, cleanup: int, refuse: bool): SelectedReader { SelectedReader(84 / divisor, cleanup, refuse) }
            """;
        const string divisor = "if marker == 2 && message.second == 84 { 0 } else { 2 }";
        const string cleanup = "if message.second == 85 || message.second == 89 { 1 } else { 0 }";
        const string shared = "let firstOpening = " + divisor + "\nlet firstCleanup = " + cleanup +
            "\nlet secondOpening = if marker == 2 { message.readOpen } else { 0 }";
        const string selectedScope = "using reader = openSelectedReader(firstOpening, firstCleanup, message.second == 88 || message.second == 89)";
        const string primary = selectedScope + " { await reader.read(if message.second == 90 { 0 } else { 2 }, 3) }";
        const string alternate = selectedScope + " { await reader.read(3, 2) }";
        var conditional = "if message.second == 87 { " + alternate + " } else { " + primary + " }";
        var selection = $$"""
            match message.second {
                choice when choice == 87 => {{alternate}}
                _ => {{primary}}
            }
            """;
        const string firstLoop = """
            for item in firstPage.items {
                (using writer = openWriter(if message.second == 86 { 0 } else { 1 }, 0) { await writer.put(item) })?
            }
            """;
        const string secondResult = "let secondPage = (using reader = openSelectedReader(opening, cleanup, false) { await reader.read(message.first, message.second) })?";
        var nextSettings = Settings.Replace("message.second == 83",
            "(message.second == 83 || firstPage.special && message.second == 87)", StringComparison.Ordinal)
            .Replace("message.readOpen", "secondOpening", StringComparison.Ordinal);

        string WithSelectedFirst(string first, string prefix = shared, string read = Read, string source = "items",
            string loop = firstLoop, string result = Invoke, string? preparation = null) =>
            Source(prefix + "\nlet firstPage = (" + first + ")?\n" + loop + "\n" + (preparation ?? nextSettings),
                read, source, result: result).Replace("actor Caller {", selectedReader + "\nactor Caller {", StringComparison.Ordinal);

        var inlineControl = conditional.Replace("firstOpening, firstCleanup", divisor + ", " + cleanup, StringComparison.Ordinal);
        var control = DSharpCompiler.Compile(WithSelectedFirst(inlineControl, prefix: "",
            preparation: nextSettings.Replace("secondOpening", "message.readOpen", StringComparison.Ordinal)), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0, string.Join("; ", control.Diagnostics));

        string[] rejected =
        [
            WithSelectedFirst(primary, read: secondResult, source: "secondPage.items"),
            WithSelectedFirst(conditional, prefix: shared.Replace("message.readOpen", "identity(message.readOpen)", StringComparison.Ordinal)),
            WithSelectedFirst(conditional.Replace("message.second == 87", "identity(message.second) == 87", StringComparison.Ordinal)),
            WithSelectedFirst(selection, loop: "let copied = firstPage.items\n" + firstLoop.Replace("in firstPage.items", "in copied", StringComparison.Ordinal)),
            WithSelectedFirst(selection, source: "firstPage.items"),
            WithSelectedFirst(conditional, read: Read + "\nlet copied = items", source: "copied"),
            WithSelectedFirst(conditional.Replace("reader.read(3, 2)", "reader.read((" + Invoke + ")?, 2)", StringComparison.Ordinal)),
            WithSelectedFirst(conditional, result: "await Invoke<Worker>(message with { first = 0 })")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership failure: {source}{Environment.NewLine}{string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string selectedChecks = """
            await Reject<DivideByZeroException>(Request(second: 84, readCleanup: 1));
            await Reject<OverflowException>(Request(second: 85, readOpen: 0));
            await Reject<DivideByZeroException>(Request(second: 86, readCleanup: 1));
            await Reject<DivideByZeroException>(Request(second: 87, readCleanup: 1));
            await Reject<OverflowException>(Request(second: 89, readOpen: 0));
            await Reject<DivideByZeroException>(Request(second: 90, readCleanup: 1));
            var firstRefusal = Request(second: 88, readOpen: 0);
            var early = new Dispatcher(firstRefusal);
            var firstTask = Start(firstRefusal, early);
            await firstTask.WaitAsync(Timeout);
            Require(early.Calls == 0 && (bool)Call("declined", Result(firstTask)),
                "The selected first reader's released Result must prevent the second acquisition and Invoke.");
            """;
        foreach (var (first, read, source) in new[] { (conditional, Read, "items"), (selection, secondResult, "secondPage.items") })
        {
            var compiled = DSharpCompiler.Compile(WithSelectedFirst(first, read: read, source: source), path);
            Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
                $"Expected a selected first reader with a checked next batch: {string.Join("; ", compiled.Diagnostics)}");
            var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
            var directory = Directory.CreateTempSubdirectory("dsharp-helper-prepared-selected-first-");
            try
            {
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                    Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                        .Replace(completion, selectedChecks + "\n" + completion, StringComparison.Ordinal));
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
                Assert.Contains("Prepared plain reader passed", output);
            }
            finally { directory.Delete(recursive: true); }
        }
    }

    [Fact]
    public async Task HelperPreparesSecondReaderAfterCommonGuard()
    {
        const string path = "helper-post-guard-settings.ds";
        const string firstBatch = """
            if message.first != 4 {
                let firstItems = using reader = openReader(if message.second == 84 { 0 } else { 1 }, if message.second == 85 || message.second == 89 { 1 } else { 0 }) { await reader.read(2, 3) }
                for item in firstItems {
                    (using writer = openWriter(if message.second == 86 { 0 } else { 1 }, 0) { await writer.put(item) })?
                }
            } else { () }
            """;
        const string guard = """if message.second == 88 || message.second == 89 { return Error("item refused") } else { () }""";

        var control = DSharpCompiler.Compile(Source(firstBatch + "\n" + Settings + "\n" + guard), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0, string.Join("; ", control.Diagnostics));

        var preparation = firstBatch + "\n" + guard + "\n" + Settings;
        var compiled = DSharpCompiler.Compile(Source(preparation), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected checked second-reader settings after the return guard: {string.Join("; ", compiled.Diagnostics)}");
        var typed = DSharpCompiler.Compile(Source(preparation,
            result: "await Invoke<OutputWorker>(OutputRequest { items = items })"), path);
        Assert.True(typed.CSharp is not null && typed.Diagnostics.Count == 0, string.Join("; ", typed.Diagnostics));

        string[] rejected =
        [
            Source(preparation + "\n" + guard),
            Source(preparation.Replace("message.readOpen", "identity(message.readOpen)", StringComparison.Ordinal)),
            Source(preparation, read: Read + "\nlet copied = items", source: "copied"),
            Source(preparation, result: "await Invoke<Worker>(message with { first = 0 })")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located DS2047: {string.Join("; ", result.Diagnostics)}");
        }

        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
        Assert.True(caller.RequiresDispatcher);
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string continuationChecks = """
            await Accept(Request());
            await Accept(Request(first: 4, second: 84));
            await Reject<DivideByZeroException>(Request(second: 84, readCleanup: 1));
            await Reject<OverflowException>(Request(second: 85, readOpen: 0));
            await Reject<DivideByZeroException>(Request(second: 86, readCleanup: 1));
            await Reject<OverflowException>(Request(second: 89, readOpen: 0));

            foreach (var request in new[] { Request(second: 88, readOpen: 0), Request(first: 4, second: 88, readOpen: 0) })
            {
                var guardedDispatcher = new Dispatcher(request);
                var early = Start(request, guardedDispatcher);
                await early.WaitAsync(Timeout);
                Require(guardedDispatcher.Calls == 0 && (bool)Call("declined", Result(early)),
                    "The common guard must return before opening the second reader or calling Invoke.");
            }
            """;
        var directory = Directory.CreateTempSubdirectory("dsharp-helper-post-guard-settings-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                    .Replace("await Accept(Request());", continuationChecks, StringComparison.Ordinal));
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
            Assert.Contains("Prepared plain reader passed", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task HelperPreparesWritersAfterSecondReaderGuard()
    {
        const string path = "helper-post-reader-writer-settings.ds";
        const string pageReader = """
            type WriterPage { items: List<int>
                special: bool }
            resource PageReader(seed: int, cleanup: int) {
                async page(first: int, second: int): WriterPage {
                    let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                    WriterPage { items = items
                        special = first >= 3 }
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openPage(divisor: int, cleanup: int): PageReader { PageReader(84 / divisor, cleanup) }
            """;
        const string firstBatch = """
            if message.first != 4 {
                let firstItems = using reader = openReader(if message.second == 84 { 0 } else { 1 }, 0) { await reader.read(2, 3) }
                for item in firstItems {
                    (using writer = openWriter(1, 0) { await writer.put(item) })?
                }
            } else { () }
            """;
        const string readPage = "let page = using reader = openPage(opening, cleanup) { await reader.page(message.first, message.second) }";
        const string guard = """if page.special && message.second == 88 { return Error("item refused") } else { () }""";
        const string writerSettings = "let writerOpening = if page.special && message.second == 91 { 0 } else { message.writerOpen }";
        const string postGuard = guard + "\n" + writerSettings;

        string WithWriterSettings(string afterRead = postGuard, string read = readPage,
            string source = "page.items", string result = Invoke) =>
            Source(firstBatch + "\n" + Settings, read + "\n" + afterRead, source,
                prepare: Prepare.Replace("message.writerOpen", "writerOpening", StringComparison.Ordinal), result: result)
                .Replace("actor Caller {", pageReader + "\nactor Caller {", StringComparison.Ordinal);

        var control = DSharpCompiler.Compile(WithWriterSettings(writerSettings + "\n" + guard), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0, string.Join("; ", control.Diagnostics));
        var compiled = DSharpCompiler.Compile(WithWriterSettings(), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected writer settings after the released reader guard: {string.Join("; ", compiled.Diagnostics)}");
        var typed = DSharpCompiler.Compile(WithWriterSettings(result: "await Invoke<OutputWorker>(OutputRequest { items = page.items })"), path);
        Assert.True(typed.CSharp is not null && typed.Diagnostics.Count == 0, string.Join("; ", typed.Diagnostics));

        string[] rejected =
        [
            WithWriterSettings(postGuard.Replace("message.writerOpen", "identity(message.writerOpen)", StringComparison.Ordinal)),
            WithWriterSettings(postGuard + "\n" + guard),
            WithWriterSettings(postGuard + "\nlet copied = page.items", source: "copied"),
            WithWriterSettings(read: readPage.Replace("reader.page(message.first,", "reader.page((" + Invoke + ")?,", StringComparison.Ordinal)),
            WithWriterSettings(result: "await Invoke<Worker>(message with { first = 0 })")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership diagnostic: {source}{Environment.NewLine}{string.Join("; ", result.Diagnostics)}");
        }

        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
        Assert.True(caller.RequiresDispatcher);
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string guardChecks = """
            await Accept(Request(first: 4, second: 84));
            await Accept(Request(first: 2, second: 91));
            await Reject<DivideByZeroException>(Request(second: 84, readCleanup: 1));
            await Reject<OverflowException>(Request(second: 88, readCleanup: 1, writerOpen: 0));
            await Reject<DivideByZeroException>(Request(second: 91, writerCleanup: 1));
            foreach (var request in new[] { Request(second: 88, writerOpen: 0), Request(first: 4, second: 88, writerOpen: 0) })
            {
                var guardedDispatcher = new Dispatcher(request);
                var early = Start(request, guardedDispatcher);
                await early.WaitAsync(Timeout);
                Require(guardedDispatcher.Calls == 0 && (bool)Call("declined", Result(early)),
                    "Refusal from the released reader data must prevent writer acquisition and Invoke.");
            }
            """;
        var directory = Directory.CreateTempSubdirectory("dsharp-helper-post-reader-writer-settings-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                    .Replace(completion, guardChecks + "\n" + completion, StringComparison.Ordinal));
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
            Assert.Contains("Prepared plain reader passed", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task HelperPreparesWritersAfterOptionalReaderGuard()
    {
        const string path = "helper-optional-arm-writer-settings.ds";
        const string pageReader = """
            type WriterPage { items: List<int>
                special: bool }
            resource PageReader(seed: int, cleanup: int) {
                async page(first: int, second: int): WriterPage {
                    let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                    WriterPage { items = items
                        special = first >= 3 }
                }
                async first(): Result<List<int>, string> { Success([await later(2), 3]) }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openPage(divisor: int, cleanup: int): PageReader { PageReader(84 / divisor, cleanup) }
            """;
        const string firstBatch = """
            let first = using reader = openPage(1, if message.second == 85 { 1 } else { 0 }) { await reader.first() }
            let firstItems = first?
            for item in firstItems {
                (using writer = openWriter(1, 0) { await writer.put(item) })?
            }
            """;
        const string guard = """if page.special && message.second == 88 { return Error("item refused") } else { () }""";
        const string settings = "let writerOpening = if page.special && message.second == 91 { 0 } else { message.writerOpen }";
        const string read = "let page = using reader = openPage(opening, cleanup) { await reader.page(message.first, message.second) }";

        string Program(string preparation = guard + "\n" + settings, string source = "page.items",
            string result = Invoke, string reader = read, bool reverse = false)
        {
            var arm = $$"""
                {{Settings}}
                {{reader}}
                {{preparation}}
                for item in {{source}} {
                    {{Prepare.Replace("message.writerOpen", "writerOpening", StringComparison.Ordinal)}}
                    {{Write}}
                }
                """;
            var selected = reverse
                ? "if message.first == 4 { () } else {\n" + arm + "\n}"
                : "if message.first != 4 {\n" + arm + "\n} else { () }";
            return Module + "\n" + pageReader + $$"""

                actor Caller {
                    async finish(marker: int, message: Request): Result<int, string> {
                        {{firstBatch}}
                        {{selected}}
                        {{result}}
                    }
                    Handle(message: Request): Result<int, string> { await finish(2, message) }
                }
                """;
        }

        var control = DSharpCompiler.Compile(Program(settings + "\n" + guard), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0, string.Join("; ", control.Diagnostics));
        var compiled = DSharpCompiler.Compile(Program(), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected checked optional writer settings after the guard: {string.Join("; ", compiled.Diagnostics)}");
        var typed = DSharpCompiler.Compile(Program(reverse: true,
            result: "await Invoke<OutputWorker>(OutputRequest { items = firstItems })"), path);
        Assert.True(typed.CSharp is not null && typed.Diagnostics.Count == 0, string.Join("; ", typed.Diagnostics));

        string[] rejected =
        [
            Program(guard + "\n" + settings + "\n" + guard),
            Program(guard + "\n" + settings.Replace("message.writerOpen", "identity(message.writerOpen)", StringComparison.Ordinal)),
            Program(guard + "\n" + settings + "\nlet copied = page.items", source: "copied"),
            Program(source: "firstItems"),
            Program(reader: read.Replace("reader.page(message.first,", "reader.page((" + Invoke + ")?,", StringComparison.Ordinal)),
            Program(result: "await Invoke<Worker>(message with { first = 0 })")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership diagnostic: {string.Join("; ", result.Diagnostics)}");
        }

        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
        Assert.True(caller.RequiresDispatcher);
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string guardChecks = """
            await Accept(Request(first: 4, second: 88, readOpen: 0, readCleanup: 1, writerOpen: 0));
            await Accept(Request(first: 2, second: 91));
            await Reject<OverflowException>(Request(second: 85, readOpen: 0));
            await Reject<OverflowException>(Request(second: 88, readCleanup: 1, writerOpen: 0));
            await Reject<DivideByZeroException>(Request(second: 91, writerCleanup: 1));

            var guarded = Request(second: 88, writerOpen: 0);
            var guardedDispatcher = new Dispatcher(guarded);
            var early = Start(guarded, guardedDispatcher);
            await early.WaitAsync(Timeout);
            Require(guardedDispatcher.Calls == 0 && (bool)Call("declined", Result(early)),
                "Refusal in the selected arm must prevent writer acquisition and Invoke.");
            """;
        var directory = Directory.CreateTempSubdirectory("dsharp-helper-optional-arm-writer-settings-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                    .Replace(completion, guardChecks + "\n" + completion, StringComparison.Ordinal));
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
            Assert.Contains("Prepared plain reader passed", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task HelperPreparesFirstWritersAfterReaderGuard()
    {
        const string path = "helper-first-post-guard-writers.ds";
        const string firstReader = """
            type FirstPage { items: List<int>
                special: bool }
            resource FirstReader(seed: int, cleanup: int) {
                async page(): FirstPage {
                    FirstPage { items = [await later(2), 3]
                        special = seed == 42 }
                }
                async read(): Result<FirstPage, string> {
                    Success(FirstPage { items = [await later(2), 3]
                        special = seed == 42 })
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openFirstReader(divisor: int, cleanup: int): FirstReader { FirstReader(84 / divisor, cleanup) }
            """;
        const string firstScope = "using reader = openFirstReader(if message.second == 84 { 0 } else { 2 }, if message.second == 85 || message.second == 89 { 1 } else { 0 })";
        const string plain = "let firstPage = " + firstScope + " { await reader.page() }";
        const string inline = "let firstPage = (" + firstScope + " { await reader.read() })?";
        const string guard = """if firstPage.special && (message.second == 88 || message.second == 89) { return Error("item refused") } else { () }""";
        const string settings = "let firstOpening = if firstPage.special && (message.second == 86 || message.second == 88) { 0 } else { 1 }";
        const string loop = "for item in firstPage.items { (using writer = openWriter(firstOpening, 0) { await writer.put(item) })? }";
        const string continuation = guard + "\n" + settings;
        var secondSettings = Settings.Replace("message.second == 83",
            "(message.second == 83 || firstPage.special && message.second == 87)", StringComparison.Ordinal);

        string WithFirstGuard(string first = plain, string preparation = continuation, string firstLoop = loop,
            string source = "items", string result = Invoke) =>
            Source(first + "\n" + preparation + "\n" + firstLoop + "\n" + secondSettings,
                source: source, result: result)
                .Replace("actor Caller {", firstReader + "\nactor Caller {", StringComparison.Ordinal);

        var control = DSharpCompiler.Compile(WithFirstGuard(preparation: settings + "\n" + guard), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0, string.Join("; ", control.Diagnostics));
        var typed = DSharpCompiler.Compile(WithFirstGuard(first: inline,
            result: "await Invoke<OutputWorker>(OutputRequest { items = items })"), path);
        Assert.True(typed.CSharp is not null && typed.Diagnostics.Count == 0, string.Join("; ", typed.Diagnostics));

        string[] rejected =
        [
            WithFirstGuard(preparation: continuation.Replace("message.second == 86", "identity(message.second) == 86", StringComparison.Ordinal)),
            WithFirstGuard(preparation: continuation + "\n" + guard),
            WithFirstGuard(preparation: continuation + "\nlet copied = firstPage.items",
                firstLoop: loop.Replace("in firstPage.items", "in copied", StringComparison.Ordinal)),
            WithFirstGuard(firstLoop: ""),
            WithFirstGuard(first: inline, source: "firstPage.items"),
            WithFirstGuard(result: "await Invoke<Worker>(message with { first = 0 })")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership diagnostic: {source}{Environment.NewLine}{string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string guardChecks = """
            await Reject<DivideByZeroException>(Request(second: 84, readCleanup: 1));
            await Reject<OverflowException>(Request(second: 85, readOpen: 0));
            await Reject<DivideByZeroException>(Request(second: 86, readCleanup: 1));
            await Reject<DivideByZeroException>(Request(second: 87, readCleanup: 1));
            await Reject<OverflowException>(Request(second: 89, readOpen: 0));
            var firstRefusal = Request(second: 88, readOpen: 0);
            var guardedDispatcher = new Dispatcher(firstRefusal);
            var early = Start(firstRefusal, guardedDispatcher);
            await early.WaitAsync(Timeout);
            Require(guardedDispatcher.Calls == 0 && (bool)Call("declined", Result(early)),
                "Refusal must prevent the first writers, second acquisition and Invoke.");
            """;
        foreach (var first in new[] { plain, inline })
        {
            var compiled = DSharpCompiler.Compile(WithFirstGuard(first), path);
            Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
                $"Expected writer settings after the first reader guard: {string.Join("; ", compiled.Diagnostics)}");
            var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
            Assert.True(caller.RequiresDispatcher);
            var directory = Directory.CreateTempSubdirectory("dsharp-helper-first-post-guard-writers-");
            try
            {
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                    Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                        .Replace(completion, guardChecks + "\n" + completion, StringComparison.Ordinal));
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
                Assert.Contains("Prepared plain reader passed", output);
            }
            finally { directory.Delete(recursive: true); }
        }
    }

    [Fact]
    public async Task DirectAndRelayedInvokePrepareReaderAfterBatchGuard()
    {
        const string path = "handle-post-guard-reader-settings.ds";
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
            fn openBatch(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            async fn relay(marker: int, message: Request): Result<int, string> { await Invoke<Worker>(message) }
            """;
        const string firstBatch = """
            let initial = using reader = openBatch(1, if message.second == 85 || message.second == 89 { 1 } else { 0 }) { await reader.read(2, 3) }
            let firstItems = initial?
            for item in firstItems {
                (using writer = openWriter(1, 0) { await writer.put(item) })?
            }
            """;
        const string guard = """if message.second == 88 || message.second == 89 { return Error("item refused") } else { () }""";
        const string settings = """
            let opening = if message.second == 83 { 0 } else { message.readOpen }
            let cleanup = if message.second == 82 { 1 } else { message.readCleanup }
            """;
        const string read = "using reader = openBatch(opening, cleanup) { await reader.read(message.first, message.second) }";
        const string named = "let next = " + read + "\nlet items = next?";
        const string inline = "let items = (" + read + ")?";
        const string relayed = "await relay(2, message)";
        const string afterGuard = guard + "\n" + settings;

        string WithGuard(string preparation = afterGuard, string laterRead = named, string source = "items",
            string result = Invoke, bool optionalFirst = false)
        {
            var first = optionalFirst
                ? "if message.first != 4 {\n" + firstBatch + "\n} else { () }"
                : firstBatch;
            return Module + "\n" + reader + $$"""

                actor Caller { Handle(message: Request): Result<int, string> {
                    {{first}}
                    {{preparation}}
                    {{laterRead}}
                    for item in {{source}} {
                        {{Prepare}}
                        {{Write}}
                    }
                    {{result}}
                } }
                """;
        }

        foreach (var control in new[] {
            WithGuard(settings + "\n" + guard),
            WithGuard(settings + "\n" + guard, inline, result: relayed, optionalFirst: true) })
        {
            var compiled = DSharpCompiler.Compile(control, path);
            Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0, string.Join("; ", compiled.Diagnostics));
        }
        string[] rejected =
        [
            WithGuard(afterGuard + "\n" + guard),
            WithGuard(afterGuard.Replace("message.readOpen", "identity(message.readOpen)", StringComparison.Ordinal)),
            WithGuard(laterRead: named.Replace("let items = next?", "let copied = next\nlet items = copied?", StringComparison.Ordinal)),
            WithGuard(source: "firstItems"),
            WithGuard(laterRead: named.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            WithGuard(laterRead: inline, result: "await relay(2, message with { first = 0 })", optionalFirst: true)
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership diagnostic: {string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string guardChecks = """
            await Reject<OverflowException>(Request(second: 85, readOpen: 0));
            await Reject<OverflowException>(Request(second: 89, readOpen: 0));
            var guarded = Request(second: 88, readOpen: 0, writerOpen: 0);
            var guardedDispatcher = new Dispatcher(guarded);
            var early = Start(guarded, guardedDispatcher);
            await early.WaitAsync(Timeout);
            Require(guardedDispatcher.Calls == 0 && (bool)Call("declined", Result(early)),
                "The common guard must stop before a later acquisition or Invoke.");
            """;
        foreach (var useRelay in new[] { false, true })
        {
            var source = WithGuard(laterRead: useRelay ? inline : named,
                result: useRelay ? relayed : Invoke, optionalFirst: useRelay);
            var compiled = DSharpCompiler.Compile(source, path);
            Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
                $"Expected checked reader preparation after the common guard: {string.Join("; ", compiled.Diagnostics)}");
            var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
            Assert.True(caller.RequiresDispatcher);
            var checks = useRelay ? guardChecks + "\nawait Accept(Request(first: 4, second: 85));" : guardChecks;
            var directory = Directory.CreateTempSubdirectory("dsharp-handle-post-guard-reader-settings-");
            try
            {
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                    Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                        .Replace(completion, checks + "\n" + completion, StringComparison.Ordinal));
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
                Assert.Contains("Prepared plain reader passed", output);
            }
            finally { directory.Delete(recursive: true); }
        }
    }

    [Fact]
    public async Task DirectAndRelayedInvokePrepareFirstReaderSettings()
    {
        const string path = "handle-leading-reader-settings.ds";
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
            fn openBatch(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            async fn relay(marker: int, message: Request): Result<int, string> { await Invoke<Worker>(message) }
            """;
        const string settings = """
            let firstOpening = if message.second == 84 { 0 } else { 2 }
            let firstCleanup = if message.second == 85 { 1 } else { 0 }
            """;
        const string firstBatch = """
            let initial = using reader = openBatch(firstOpening, firstCleanup) { await reader.read(2, 3) }
            let firstItems = initial?
            for item in firstItems {
                (using writer = openWriter(1, 0) { await writer.put(item) })?
            }
            """;
        const string nextBatch = """
            let opening = if message.second == 83 || message.second == 85 { 0 } else { message.readOpen }
            let cleanup = if message.second == 82 || message.second == 84 { 1 } else { message.readCleanup }
            let next = using reader = openBatch(opening, cleanup) { await reader.read(message.first, message.second) }
            let items = next?
            """;
        const string relayed = "await relay(2, message)";

        string WithBatches(string preparation = settings, string first = firstBatch, string source = "items",
            string result = Invoke, bool optionalFirst = false)
        {
            var initial = optionalFirst ? "if message.first != 4 {\n" + first + "\n} else { () }" : first;
            return Module + "\n" + reader + $$"""

                actor Caller { Handle(message: Request): Result<int, string> {
                    {{preparation}}
                    {{initial}}
                    {{nextBatch}}
                    for item in {{source}} {
                        {{Prepare}}
                        {{Write}}
                    }
                    {{result}}
                } }
                """;
        }

        var inlineControl = firstBatch.Replace("firstOpening, firstCleanup",
            "if message.second == 84 { 0 } else { 2 }, if message.second == 85 { 1 } else { 0 }",
            StringComparison.Ordinal);
        foreach (var control in new[] {
            WithBatches("", inlineControl),
            WithBatches("", inlineControl, result: relayed, optionalFirst: true) })
        {
            var compiled = DSharpCompiler.Compile(control, path);
            Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0, string.Join("; ", compiled.Diagnostics));
        }
        string[] rejected =
        [
            WithBatches(settings.Replace("message.second == 84", "identity(message.second) == 84", StringComparison.Ordinal)),
            WithBatches(settings.Replace("else { 2 }", "else { message.readOpen + 1 }", StringComparison.Ordinal)),
            WithBatches(first: firstBatch.Replace("let firstItems = initial?", "let copied = initial\nlet firstItems = copied?", StringComparison.Ordinal)),
            WithBatches(source: "firstItems"),
            WithBatches(first: firstBatch.Replace("reader.read(2,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            WithBatches(result: "await relay(2, message with { first = 0 })", optionalFirst: true)
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership diagnostic: {string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string firstReaderChecks = """
            await Reject<DivideByZeroException>(Request(second: 84));
            await Reject<OverflowException>(Request(second: 85));
            """;
        foreach (var useRelay in new[] { false, true })
        {
            var source = WithBatches(result: useRelay ? relayed : Invoke, optionalFirst: useRelay);
            var compiled = DSharpCompiler.Compile(source, path);
            Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
                $"Expected checked settings before the first reader: {string.Join("; ", compiled.Diagnostics)}");
            var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
            Assert.True(caller.RequiresDispatcher);
            var checks = useRelay
                ? firstReaderChecks + "\nawait Accept(Request(first: 4));\n" +
                  "await Reject<OverflowException>(Request(first: 4, second: 84));"
                : firstReaderChecks;
            var directory = Directory.CreateTempSubdirectory("dsharp-handle-leading-reader-settings-");
            try
            {
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                    Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                        .Replace(completion, checks + "\n" + completion, StringComparison.Ordinal));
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
                Assert.Contains("Prepared plain reader passed", output);
            }
            finally { directory.Delete(recursive: true); }
        }
    }

    [Fact]
    public async Task DirectAndRelayedInvokePrepareSelectedReaderArm()
    {
        const string path = "handle-optional-arm-reader-settings.ds";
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
            fn openBatch(divisor: int, cleanup: int): BatchReader { BatchReader(84 / divisor, cleanup) }
            async fn relay(marker: int, message: Request): Result<int, string> { await Invoke<Worker>(message) }
            """;
        const string required = """
            let outcome = using reader = openBatch(2, 0) { await reader.read(2, 3) }
            let requiredItems = outcome?
            for item in requiredItems {
                (using writer = openWriter(1, 0) { await writer.put(item) })?
            }
            """;
        const string opening = "if message.second == 83 { 0 } else { message.readOpen }";
        const string cleanup = "if message.second == 82 { 1 } else { message.readCleanup }";
        const string settings = "let opening = " + opening + "\nlet cleanup = " + cleanup;
        const string read = "using reader = openBatch(opening, cleanup) { await reader.read(message.first, message.second) }";
        const string named = "let selectedOutcome = " + read + "\nlet items = selectedOutcome?";
        const string inline = "let items = (" + read + ")?";
        const string relayed = "await relay(2, message)";

        string WithArm(bool useRelay, string preparation = settings, string? selectionRead = null,
            string writerSource = "items", string? tail = null)
        {
            var arm = $$"""
                {{preparation}}
                {{selectionRead ?? (useRelay ? named : inline)}}
                for item in {{writerSource}} {
                    {{Prepare}}
                    {{Write}}
                }
                """;
            var optional = useRelay
                ? "if message.first != 4 {\n" + arm + "\n} else { () }"
                : "if message.first == 4 { () } else {\n" + arm + "\n}";
            var batches = useRelay ? optional + "\n" + required : required + "\n" + optional;
            return Module + "\n" + reader + $$"""

                actor Caller { Handle(message: Request): Result<int, string> {
                    {{batches}}
                    {{tail ?? (useRelay ? relayed : Invoke)}}
                } }
                """;
        }

        foreach (var useRelay in new[] { false, true })
        {
            var control = WithArm(useRelay, "", (useRelay ? named : inline).Replace(
                "opening, cleanup", opening + ", " + cleanup, StringComparison.Ordinal));
            var compiled = DSharpCompiler.Compile(control, path);
            Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0, string.Join("; ", compiled.Diagnostics));
        }
        string[] rejected =
        [
            WithArm(true, settings.Replace("message.readOpen", "identity(message.readOpen)", StringComparison.Ordinal)),
            WithArm(true, selectionRead: named.Replace("let items = selectedOutcome?",
                "let copied = selectedOutcome\nlet items = copied?", StringComparison.Ordinal)),
            WithArm(false, writerSource: "requiredItems"),
            WithArm(false, selectionRead: inline.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            WithArm(true, tail: "await relay(2, message with { first = 0 })")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership diagnostic: {string.Join("; ", result.Diagnostics)}");
        }
        var escaped = DSharpCompiler.Compile(WithArm(false,
            tail: "await Invoke<OutputWorker>(OutputRequest { items = [opening] })"), path);
        Assert.Null(escaped.CSharp);
        Assert.Contains(escaped.Diagnostics, diagnostic => diagnostic.Code == "DS2007" && diagnostic.Path == path);

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string skipped = "await Accept(Request(first: 4, second: 83, readOpen: 0, readCleanup: 1, writerOpen: 0));";
        foreach (var useRelay in new[] { false, true })
        {
            var compiled = DSharpCompiler.Compile(WithArm(useRelay), path);
            Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
                $"Expected immutable settings for the selected reader: {string.Join("; ", compiled.Diagnostics)}");
            var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
            Assert.True(caller.RequiresDispatcher);
            var directory = Directory.CreateTempSubdirectory("dsharp-handle-optional-arm-reader-settings-");
            try
            {
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                    Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                        .Replace(completion, skipped + "\n" + completion, StringComparison.Ordinal));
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
                Assert.Contains("Prepared plain reader passed", output);
            }
            finally { directory.Delete(recursive: true); }
        }
    }

    [Fact]
    public async Task DirectAndRelayedInvokeUsePlainReaderInOptionalBatch()
    {
        const string path = "handle-optional-plain-reader.ds";
        const string reader = """
            resource BatchReader(seed: int) {
                async read(first: int, second: int): Result<List<int>, string> {
                    let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                    Success(items)
                }
                async release(): Unit {
                    let done = await later(0)
                    ()
                }
            }
            fn openBatch(divisor: int): BatchReader { BatchReader(84 / divisor) }
            async fn relay(marker: int, message: Request): Result<int, string> { await Invoke<Worker>(message) }
            """;
        const string required = """
            let outcome = using reader = openBatch(if message.second == 85 { 0 } else { 2 }) { await reader.read(2, 3) }
            let requiredItems = outcome?
            for item in requiredItems {
                (using writer = openWriter(1, 0) { await writer.put(item) })?
            }
            """;
        const string resultControl = """
            let optionalOutcome = using reader = openBatch(opening) { await reader.read(message.first, message.second) }
            let items = optionalOutcome?
            """;
        const string settings = """
            let opening = if message.second == 83 { 0 } else { message.readOpen }
            let cleanup = if message.second == 82 || message.second == 85 { 1 } else { message.readCleanup }
            """;

        string WithArm(bool useRelay, string read = Read, string writerSource = "items", string? tail = null)
        {
            var arm = $$"""
                {{settings}}
                {{read}}
                for item in {{writerSource}} {
                    {{Prepare}}
                    {{Write}}
                }
                """;
            var optional = useRelay
                ? "if message.first != 4 {\n" + arm + "\n} else { () }"
                : "if message.first == 4 { () } else {\n" + arm + "\n}";
            var batches = useRelay ? optional + "\n" + required : required + "\n" + optional;
            return Module + "\n" + reader + $$"""

                actor Caller { Handle(message: Request): Result<int, string> {
                    {{batches}}
                    {{tail ?? (useRelay ? "await relay(2, message)" : Invoke)}}
                } }
                """;
        }

        foreach (var useRelay in new[] { false, true })
        {
            var control = DSharpCompiler.Compile(WithArm(useRelay, resultControl), path);
            Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0, string.Join("; ", control.Diagnostics));
        }
        string[] rejected =
        [
            WithArm(true, Read + "\nlet copied = items", "copied"),
            WithArm(false, writerSource: "requiredItems"),
            WithArm(true, "let items: List<int> = [message.first, message.second]"),
            WithArm(false, Read.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            WithArm(true, tail: "await relay(2, message with { first = 0 })")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership diagnostic: {string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string skipped = "await Accept(Request(first: 4, second: 83, readOpen: 0, readCleanup: 1, writerOpen: 0));";
        foreach (var useRelay in new[] { false, true })
        {
            var compiled = DSharpCompiler.Compile(WithArm(useRelay), path);
            Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
                $"Expected an optional plain reader batch: {string.Join("; ", compiled.Diagnostics)}");
            var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
            Assert.True(caller.RequiresDispatcher);
            var firstFault = useRelay ? "OverflowException" : "DivideByZeroException";
            var checks = skipped + $"\nawait Reject<{firstFault}>(Request(second: 85, writerOpen: 0));";
            var directory = Directory.CreateTempSubdirectory("dsharp-handle-optional-plain-reader-");
            try
            {
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                    Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                        .Replace(completion, checks + "\n" + completion, StringComparison.Ordinal));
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
                Assert.Contains("Prepared plain reader passed", output);
            }
            finally { directory.Delete(recursive: true); }
        }
    }

    [Fact]
    public async Task DirectAndRelayedInvokeUsePlainReaderAfterOptionalBatch()
    {
        const string path = "handle-required-plain-reader.ds";
        const string typedReader = """
            resource TypedReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<List<int>, string> {
                    let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                    Success(items)
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openTyped(divisor: int, cleanup: int): TypedReader { TypedReader(84 / divisor, cleanup) }
            async fn relay(message: Request): Result<int, string> { await Invoke<Worker>(message) }
            """;
        const string settings = """
            let opening = if message.second == 83 { 0 } else { message.readOpen }
            let cleanup = if message.second == 82 { 1 } else { message.readCleanup }
            """;
        const string typedControl = """
            let outcome = using reader = openTyped(opening, cleanup) { await reader.read(message.first, message.second) }
            let items = outcome?
            """;

        string WithBatches(bool useRelay, string read = Read, string loopSource = "items", string? tail = null,
            bool skipRequired = false)
        {
            var firstReader = useRelay
                ? "using reader = openReader(firstOpening, firstCleanup) { await reader.read(2, 3) }"
                : "(using reader = openTyped(firstOpening, firstCleanup) { await reader.read(2, 3) })?";
            var first = $$"""
                let firstOpening = if message.second == 84 { 0 } else { 2 }
                let firstCleanup = if message.second == 85 { 1 } else { 0 }
                let firstItems = {{firstReader}}
                for item in firstItems { (using writer = openWriter(1, 0) { await writer.put(item) })? }
                """;
            var optional = useRelay
                ? "if message.first != 4 {\n" + first + "\n} else { () }"
                : "if message.first == 4 { () } else {\n" + first + "\n}";
            var required = $$"""
                {{settings}}
                {{read}}
                for item in {{loopSource}} {
                    {{Prepare}}
                    {{Write}}
                }
                """;
            if (skipRequired) required = "if message.second != 89 {\n" + required + "\n} else { () }";
            return Module + "\n" + typedReader + $$"""

                actor Caller { Handle(message: Request): Result<int, string> {
                    {{optional}}
                    if message.second == 88 { return Error("item refused") } else { () }
                    {{required}}
                    {{tail ?? (useRelay ? "await relay(message)" : Invoke)}}
                } }
                """;
        }

        foreach (var useRelay in new[] { false, true })
        {
            var control = DSharpCompiler.Compile(WithBatches(useRelay, typedControl), path);
            Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0, string.Join("; ", control.Diagnostics));
        }
        (string Source, string Code)[] rejected =
        [
            (WithBatches(true, Read + "\nlet copied = items", "copied"), "DS2047"),
            (WithBatches(false, loopSource: "firstItems"), "DS2007"),
            (WithBatches(true, "let items = [message.first, message.second]"), "DS2047"),
            (WithBatches(false, Read.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)), "DS2047"),
            (WithBatches(true, tail: "await relay(message with { first = 0 })"), "DS2047"),
            (WithBatches(false, skipRequired: true), "DS2047")
        ];
        foreach (var (source, code) in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected a located {code}: {string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");
        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string extraChecks = """
            await Accept(Request(first: 4, second: 84));
            await Reject<OverflowException>(Request(second: 85, readOpen: 0));
            await Reject<DivideByZeroException>(Request(first: 4, second: 85, readOpen: 0));
            var guardedInput = Request(second: 88, readOpen: 0);
            var guardedDispatcher = new Dispatcher(guardedInput);
            var guarded = Start(guardedInput, guardedDispatcher);
            await guarded.WaitAsync(Timeout);
            Require(guardedDispatcher.Calls == 0 && (bool)Call("declined", Result(guarded)),
                "The inter-batch guard must stop before the required reader or Invoke.");
            """;
        foreach (var useRelay in new[] { false, true })
        {
            var compiled = DSharpCompiler.Compile(WithBatches(useRelay), path);
            Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
                $"Expected the required plain reader after optional work: {string.Join("; ", compiled.Diagnostics)}");
            var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
            Assert.True(caller.RequiresDispatcher);
            var directory = Directory.CreateTempSubdirectory("dsharp-handle-required-plain-reader-");
            try
            {
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                    Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                        .Replace(completion, extraChecks + "\n" + completion, StringComparison.Ordinal));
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
                Assert.Contains("Prepared plain reader passed", output);
            }
            finally { directory.Delete(recursive: true); }
        }
    }

    [Fact]
    public async Task DirectAndRelayedInvokeUsePlainReaderBeforeOptionalBatch()
    {
        const string path = "handle-first-plain-reader.ds";
        const string definitions = """
            resource ResultReader(seed: int, cleanup: int) {
                async read(first: int, second: int): Result<List<int>, string> {
                    let items: List<int> = if seed > 0 { [await later(first), second] } else { [] }
                    Success(items)
                }
                async release(): Unit {
                    let checked = 2147483647 + await later(cleanup)
                    ()
                }
            }
            fn openResult(divisor: int, cleanup: int): ResultReader { ResultReader(84 / divisor, cleanup) }
            async fn relay(marker: int, message: Request): Result<int, string> { await Invoke<Worker>(message) }
            """;
        const string requiredSettings = """
            let firstOpening = if message.second == 84 { 0 } else { 2 }
            let firstCleanup = if message.second == 85 { 1 } else { 0 }
            """;
        const string required = "let firstItems = using reader = openReader(firstOpening, firstCleanup) { await reader.read(2, 3) }";
        const string controlReader = """
            let received = using reader = openResult(firstOpening, firstCleanup) { await reader.read(2, 3) }
            let firstItems = received?
            """;
        const string optionalSettings = """
            let opening = if message.second == 83 || message.second == 85 || message.second == 88 { 0 } else { message.readOpen }
            let cleanup = if message.second == 82 || message.second == 84 { 1 } else { message.readCleanup }
            """;

        string WithBatches(bool useRelay, string firstRead = required, string firstSource = "firstItems",
            string optionalSource = "items", string? result = null)
        {
            var laterBatch = $$"""
                {{optionalSettings}}
                {{Read}}
                for item in {{optionalSource}} {
                    {{Prepare}}
                    {{Write}}
                }
                """;
            var optional = useRelay
                ? "if message.second != 89 {\n" + laterBatch + "\n} else { () }"
                : "if message.second == 89 { () } else {\n" + laterBatch + "\n}";
            return Module + "\n" + definitions + $$"""

                actor Caller { Handle(message: Request): Result<int, string> {
                    {{requiredSettings}}
                    {{firstRead}}
                    for item in {{firstSource}} {
                        (using writer = openWriter(1, 0) { await writer.put(item) })?
                    }
                    if message.second == 88 { return Error("item refused") } else { () }
                    {{optional}}
                    {{result ?? (useRelay ? "await relay(2, message)" : Invoke)}}
                } }
                """;
        }

        foreach (var useRelay in new[] { false, true })
        {
            var control = DSharpCompiler.Compile(WithBatches(useRelay, controlReader), path);
            Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0, string.Join("; ", control.Diagnostics));
        }
        string[] rejected =
        [
            WithBatches(true, required + "\nlet copied = firstItems", firstSource: "copied"),
            WithBatches(false, optionalSource: "firstItems"),
            WithBatches(true, "let firstItems: List<int> = [2, 3]"),
            WithBatches(false, required.Replace("reader.read(2,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal)),
            WithBatches(true, result: "await relay(2, message with { first = 0 })")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership diagnostic: {string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string checks = """
            await Reject<DivideByZeroException>(Request(second: 84));
            await Reject<OverflowException>(Request(second: 85, writerOpen: 0));
            await Accept(Request(second: 89, readOpen: 0, readCleanup: 1, writerOpen: 0));
            var earlyRequest = Request(second: 88, readOpen: 0, writerOpen: 0);
            var earlyDispatcher = new Dispatcher(earlyRequest);
            var stopped = Start(earlyRequest, earlyDispatcher);
            await stopped.WaitAsync(Timeout);
            Require(earlyDispatcher.Calls == 0 && (bool)Call("declined", Result(stopped)),
                "The common guard must return before optional work or Invoke.");
            """;
        foreach (var useRelay in new[] { false, true })
        {
            var compiled = DSharpCompiler.Compile(WithBatches(useRelay), path);
            Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
                $"Expected a required plain reader before the optional batch: {string.Join("; ", compiled.Diagnostics)}");
            var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
            Assert.True(caller.RequiresDispatcher);
            var directory = Directory.CreateTempSubdirectory("dsharp-handle-first-plain-reader-");
            try
            {
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                    Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                        .Replace(completion, checks + "\n" + completion, StringComparison.Ordinal));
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
                Assert.Contains("Prepared plain reader passed", output);
            }
            finally { directory.Delete(recursive: true); }
        }
    }

    [Fact]
    public async Task DirectAndRelayedInvokeSelectPlainReaderInOptionalBatch()
    {
        const string path = "handle-selected-plain-reader.ds";
        const string primary = "using reader = openReader(opening, cleanup) { await reader.read(message.first, message.second) }";
        const string alternate = "using reader = openReader(alternateOpening, cleanup) { await reader.read(message.first, message.second) }";
        const string settings = """
            let opening = if message.second == 83 { 0 } else { message.readOpen }
            let alternateOpening = if message.second == 86 { 0 } else { opening }
            let cleanup = if message.second == 82 { 1 } else { message.readCleanup }
            """;
        const string required = """
            let requiredItems = using reader = openReader(2, 0) { await reader.read(2, 3) }
            for item in requiredItems { (using writer = openWriter(1, 0) { await writer.put(item) })? }
            """;
        const string relay = "async fn relay(marker: int, message: Request): Result<int, string> { await Invoke<Worker>(message) }";

        static string Select(bool useRelay, string left = primary, string right = alternate,
            string condition = "message.first < 4") => useRelay
            ? $"match ({condition}) {{\ntrue => {left}\nfalse => {right}\n}}"
            : $"if {condition} {{ {left} }} else {{ {right} }}";

        string WithBatches(bool useRelay, string selected, string loopSource = "items", string? tail = null,
            string extra = "")
        {
            var arm = $$"""
                {{settings}}
                let items = {{selected}}
                {{extra}}
                for item in {{loopSource}} {
                    {{Prepare}}
                    {{Write}}
                }
                """;
            var optional = useRelay
                ? "if message.second != 89 {\n" + arm + "\n} else { () }"
                : "if message.second == 89 { () } else {\n" + arm + "\n}";
            var batches = useRelay ? optional + "\n" + required : required + "\n" + optional;
            return Module + "\n" + relay + $$"""

                actor Caller { Handle(message: Request): Result<int, string> {
                    {{batches}}
                    {{tail ?? (useRelay ? "await relay(2, message)" : Invoke)}}
                } }
                """;
        }

        foreach (var useRelay in new[] { false, true })
        {
            var control = DSharpCompiler.Compile(WithBatches(useRelay, primary), path);
            Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0, string.Join("; ", control.Diagnostics));
        }
        string[] rejected =
        [
            WithBatches(false, Select(false, right: "[message.first, message.second]")),
            WithBatches(true, Select(true, left: "[message.first, message.second]")),
            WithBatches(false, Select(false), loopSource: "requiredItems"),
            WithBatches(true, Select(true), loopSource: "copied", extra: "let copied = items"),
            WithBatches(false, Select(false, condition: "identity(message.first) < 4")),
            WithBatches(true, Select(true, right: alternate.Replace("reader.read(message.first,", "reader.read((" + Invoke + ")?,", StringComparison.Ordinal))),
            WithBatches(true, Select(true), tail: "await relay(2, message with { first = 0 })")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership diagnostic: {string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");
        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string checks = """
            await Accept(Request(first: 4));
            await Accept(Request(second: 86));
            await Reject<DivideByZeroException>(Request(first: 4, second: 86));
            await Reject<OverflowException>(Request(first: 4, second: 82, writerOpen: 0));
            await Accept(Request(first: 4, second: 89, readOpen: 0, readCleanup: 1, writerOpen: 0));
            """;
        foreach (var useRelay in new[] { false, true })
        {
            var compiled = DSharpCompiler.Compile(WithBatches(useRelay, Select(useRelay)), path);
            Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
                $"Expected the selected plain reader in the optional batch: {string.Join("; ", compiled.Diagnostics)}");
            var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
            Assert.True(caller.RequiresDispatcher);
            var directory = Directory.CreateTempSubdirectory("dsharp-handle-selected-plain-reader-");
            try
            {
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                    Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                        .Replace(completion, checks + "\n" + completion, StringComparison.Ordinal));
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
                Assert.Contains("Prepared plain reader passed", output);
            }
            finally { directory.Delete(recursive: true); }
        }
    }

    [Fact]
    public async Task DirectAndRelayedInvokeSelectPlainReaderAfterOptionalBatch()
    {
        const string path = "handle-required-selected-plain-reader.ds";
        const string relay = "async fn relay(message: Request): Result<int, string> { await Invoke<Worker>(message) }";
        const string first = """
            let firstOpening = if message.second == 84 { 0 } else { 2 }
            let firstCleanup = if message.second == 85 { 1 } else { 0 }
            let firstItems = using reader = openReader(firstOpening, firstCleanup) { await reader.read(2, 3) }
            for item in firstItems { (using writer = openWriter(1, 0) { await writer.put(item) })? }
            """;
        const string settings = """
            let opening = if message.second == 83 { 0 } else { message.readOpen }
            let cleanup = if message.second == 82 { 1 } else { message.readCleanup }
            """;
        const string primary = "using reader = openReader(opening, cleanup) { await reader.read(message.first, message.second) }";
        const string alternate = "using reader = openReader(1, cleanup) { await reader.read(2, message.second) }";
        const string conditional = "let items = if message.second == 81 { " + alternate + " } else { " + primary + " }";
        const string matching = "let items = match (message.second == 81) {\ntrue => " + alternate +
            "\nfalse => " + primary + "\n}";

        string WithBatches(bool useRelay, string? read = null, string loopSource = "items", string? tail = null)
        {
            var optional = useRelay
                ? "if message.first != 4 {\n" + first + "\n} else { () }"
                : "if message.first == 4 { () } else {\n" + first + "\n}";
            return Module + "\n" + relay + $$"""

                actor Caller { Handle(message: Request): Result<int, string> {
                    {{optional}}
                    if message.second == 88 { return Error("item refused") } else { () }
                    {{settings}}
                    {{read ?? (useRelay ? matching : conditional)}}
                    for item in {{loopSource}} {
                        {{Prepare}}
                        {{Write}}
                    }
                    {{tail ?? (useRelay ? "await relay(message)" : Invoke)}}
                } }
                """;
        }

        foreach (var useRelay in new[] { false, true })
        {
            var control = DSharpCompiler.Compile(WithBatches(useRelay, Read), path);
            Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0, string.Join("; ", control.Diagnostics));
        }
        (string Source, string Code)[] rejected =
        [
            (WithBatches(false, conditional + "\nlet copied = items", "copied"), "DS2047"),
            (WithBatches(true, loopSource: "firstItems"), "DS2007"),
            (WithBatches(false, conditional.Replace(alternate, "[2, message.second]", StringComparison.Ordinal)), "DS2047"),
            (WithBatches(true, matching.Replace(primary, primary.Replace("reader.read(message.first,",
                "reader.read((" + Invoke + ")?,", StringComparison.Ordinal), StringComparison.Ordinal)), "DS2047"),
            (WithBatches(true, tail: "await relay(message with { first = 0 })"), "DS2047")
        ];
        foreach (var (source, code) in rejected)
        {
            var result = DSharpCompiler.Compile(source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected a located {code}: {string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");
        const string completion = """Console.WriteLine("Prepared plain reader passed");""";
        const string checks = """
            await Accept(Request(first: 4, second: 81, readOpen: 0));
            await Reject<OverflowException>(Request(first: 4, second: 81, readOpen: 0, readCleanup: 1));
            await Reject<DivideByZeroException>(Request(first: 4, second: 83));
            await Reject<OverflowException>(Request(second: 85, readOpen: 0));
            var guardedInput = Request(second: 88, readOpen: 0);
            var guardedDispatcher = new Dispatcher(guardedInput);
            var guarded = Start(guardedInput, guardedDispatcher);
            await guarded.WaitAsync(Timeout);
            Require(guardedDispatcher.Calls == 0 && (bool)Call("declined", Result(guarded)),
                "The guard must stop before selected reader work or Invoke.");
            """;
        foreach (var useRelay in new[] { false, true })
        {
            var compiled = DSharpCompiler.Compile(WithBatches(useRelay), path);
            Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
                $"Expected the selected required plain reader after optional work: {string.Join("; ", compiled.Diagnostics)}");
            var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
            Assert.True(caller.RequiresDispatcher);
            var directory = Directory.CreateTempSubdirectory("dsharp-handle-required-selected-plain-reader-");
            try
            {
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                    Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal)
                        .Replace(completion, checks + "\n" + completion, StringComparison.Ordinal));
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
                Assert.Contains("Prepared plain reader passed", output);
            }
            finally { directory.Delete(recursive: true); }
        }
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
            throw new TimeoutException("Generated plain reader host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, output);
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
            static object Call(string name, params object[] inputs) => Find(name).Invoke(null, inputs)!;
            static object Request(int first = 3, int second = 5, int readOpen = 1,
                int readCleanup = 0, int writerOpen = 1, int writerCleanup = 0, int decline = -1) =>
                Call("request", first, second, readOpen, readCleanup, writerOpen, writerCleanup, decline);
            static Task Start(object request, Dispatcher dispatcher) =>
                (Task)Find("CALLER_METHOD").Invoke(null, [dispatcher, request])!;
            static object Result(Task task) => task.GetType().GetProperty("Result")!.GetValue(task)!;
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static async Task Main()
            {
                await Accept(Request());
                await Accept(Request(readOpen: 99, writerOpen: 0));
                await Reject<DivideByZeroException>(Request(second: 83, readCleanup: 1));
                await Reject<OverflowException>(Request(second: 82, writerOpen: 0));
                await Reject<DivideByZeroException>(Request(first: -1));
                await Reject<OverflowException>(Request(first: 0, writerCleanup: 1));

                var input = Request(second: 80, writerOpen: 0, decline: 3);
                var dispatcher = new Dispatcher(input);
                var refused = Start(input, dispatcher);
                await refused.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("declined", Result(refused)),
                    "The item guard must stop before acquiring its writer or calling Invoke.");
                Console.WriteLine("Prepared plain reader passed");
            }

            static async Task Accept(object request)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(request, dispatcher);
                await dispatcher.Entered.Task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 1 && !pending.IsCompleted, "The helper must await one Invoke.");
                var reply = Call("reply");
                dispatcher.Reply.SetResult(reply);
                await pending.WaitAsync(Timeout);
                Require(ReferenceEquals(reply, Result(pending)), "The helper must forward the exact reply.");
            }

            static async Task Reject<T>(object request) where T : Exception
            {
                var dispatcher = new Dispatcher(request);
                try { await Start(request, dispatcher).WaitAsync(Timeout); throw new Exception("Expected a resource fault."); }
                catch (T) { }
                Require(dispatcher.Calls == 0, "Resource failure must prevent Invoke.");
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
                    throw new Exception("The helper must pass the original request to Worker.");
                Entered.SetResult();
                return (TResult)await Reply.Task;
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("Unexpected Dispatch.");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("Unexpected Publish.");
        }
        """;
}
