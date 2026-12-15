using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class BatchMixedProjectionTests
{
    private const string Module = """
        module Demo
        type Window { values: (List<int>, int) }
        type Page { window: Window }
        type Request { skip: bool
            first: int
            second: int
            readOpen: int
            readCleanup: int
            writeCleanup: int
            reject: int
            fallback: Page }
        fn request(skip: bool, first: int, second: int, readOpen: int, readCleanup: int,
            writeCleanup: int, reject: int): Request {
            Request { skip = skip
                first = first
                second = second
                readOpen = readOpen
                readCleanup = readCleanup
                writeCleanup = writeCleanup
                reject = reject
                fallback = Page { window = Window { values = ([0], 0) } } }
        }
        fn uncheckedItems(items: List<int>): List<int> { items }
        fn identity(value: int): int { value }
        async fn later(value: int): int { value }
        async fn materialize(seed: int, skip: bool, first: int, second: int): List<int> {
            if skip { [] } else { [seed / await later(first), second] }
        }
        resource Reader(seed: int, cleanup: int) {
            async readBatch(skip: bool, first: int, second: int, reject: int): (Page, int) {
                let items = await materialize(seed, skip, first, second)
                (Page { window = Window { values = (items, reject / 2) } }, seed)
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openReader(divisor: int, cleanup: int): Reader { Reader(84 / divisor, cleanup) }
        resource Writer(seed: int, cleanup: int) {
            async write(item: int, reject: int, origin: int): Unit {
                let value = if item == reject || origin <= 0 { 0 } else { item }
                let checked = seed / await later(value)
                ()
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openWriter(item: int, cleanup: int): Writer { Writer(84 / item, cleanup) }
        actor Worker { Handle(message: Request): int { message.first } }
        async fn relay(marker: int, message: Request): int { await Invoke<Worker>(message) }
        """;

    private const string ReadPage = """
        let (page, origin) = using reader = openReader(message.readOpen, message.readCleanup) { await reader.readBatch(message.skip, message.first, message.second, message.reject) }
        """;
    private const string Extract = "let (items, rejectAt) = page.window.values";
    private const string ReadBatch = ReadPage + "\n" + Extract;
    private const string Write = "await writer.write(item, rejectAt, origin)";
    private const string Loop = """
        for item in items {
            using writer = openWriter(item, message.writeCleanup) {
                await writer.write(item, rejectAt, origin)
            }
        }
        """;
    private const string Direct = "await Invoke<Worker>(message)";
    private const string Relay = "await relay(2, message)";

    private static string Handler(string name, string binding = ReadBatch, string loop = Loop, string result = Relay) => $$"""

        actor {{name}} { Handle(message: Request): int {
            {{binding}}
            {{loop}}
            {{result}}
        } }
        """;

    [Fact]
    public async Task ReleasedPageTupleSuppliesTheLoopAndWriterBeforeOrdinaryRelay()
    {
        const string path = "batch-mixed-projection.ds";
        var compiled = DSharpCompiler.Compile(Module + Handler("DirectCaller", result: Direct) + Handler("RelayCaller"), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected mixed projections from the released reader in both entries: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Handler("Bad", ReadPage + "\n" + Extract.Replace("page.window", "message.fallback.window", StringComparison.Ordinal)),
            Handler("Bad", ReadPage + "\nlet alias = page\n" + Extract.Replace("page.window", "alias.window", StringComparison.Ordinal)),
            Handler("Bad", ReadPage + "\nlet payload = page.window.values\n" +
                Extract.Replace("page.window.values", "payload", StringComparison.Ordinal)),
            Handler("Bad", ReadPage + "\nlet copied = Page { window = page.window }\n" +
                Extract.Replace("page.window", "copied.window", StringComparison.Ordinal)),
            Handler("Bad", ReadPage + "\n" + ReadPage.Replace("(page, origin)", "(newPage, newOrigin)", StringComparison.Ordinal) + "\n" + Extract),
            Handler("Bad", loop: Loop.Replace("in items", "in uncheckedItems(items)", StringComparison.Ordinal)),
            Handler("Bad", loop: Loop.Replace(Write, "let ignored = await Invoke<Worker>(message)\n ()", StringComparison.Ordinal)),
            Handler("Bad", result: "await relay(2, message with { first = origin })"),
            Handler("Bad", result: "await relay(rejectAt, message)")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(Module + source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected located DS2047 for unchecked mixed projection: {string.Join("; ", result.Diagnostics)}");
        }

        var callers = new[] { "DirectCaller", "RelayCaller" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-batch-mixed-projection-");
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
            Assert.Contains("batch mixed projection passed", output);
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
            throw new TimeoutException("Generated batch mixed projection host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated batch mixed projection host failed: {output}");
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
                int readOpen = 1, int readCleanup = 0, int writeCleanup = 0, int reject = 42) =>
                Find("request").Invoke(null, [skip, first, second, readOpen, readCleanup, writeCleanup, reject])!;
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static async Task Main()
            {
                string[] callerNames = [CALLER_METHODS];
                foreach (var name in callerNames)
                {
                    var handle = Find(name);
                    // An empty reader result skips the writer even with faulting inputs.
                    await Accept(handle, Request(skip: true, first: 0, second: 0, writeCleanup: 1));
                    // The reader yields 42 and a rejection value of 21. Forwarding the original 42 would fail here.
                    await Accept(handle, Request());

                    await Reject<DivideByZeroException>(handle, Request(readOpen: 0, readCleanup: 1));
                    await Reject<DivideByZeroException>(handle, Request(first: 0));
                    await Reject<OverflowException>(handle, Request(second: 0, readCleanup: 1));
                    await Reject<DivideByZeroException>(handle, Request(second: 0));
                    // Both rejected items come from the reader, even though the request contains different values.
                    await Reject<DivideByZeroException>(handle, Request(reject: 84));
                    await Reject<DivideByZeroException>(handle, Request(reject: 6));
                    await Reject<DivideByZeroException>(handle, Request(readOpen: -1));
                    await Reject<OverflowException>(handle, Request(reject: 84, writeCleanup: 1));
                    await Reject<OverflowException>(handle, Request(second: 0, writeCleanup: 1));
                }
                Console.WriteLine("batch mixed projection passed");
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
