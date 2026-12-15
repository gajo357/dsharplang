using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class BatchRecordRelayTests
{
    private const string Module = """
        module Demo
        type Page { items: List<int> }
        type Batch { page: Page }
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
                fallback = Page { items = [0] } }
        }
        fn uncheckedItems(page: Page): List<int> { page.items }
        fn identity(value: int): int { value }
        async fn later(value: int): int { value }
        async fn materialize(seed: int, skip: bool, first: int, second: int): List<int> {
            if skip { [] } else { [seed / await later(first), second] }
        }
        resource Reader(seed: int, cleanup: int) {
            async readList(skip: bool, first: int, second: int): List<int> {
                await materialize(seed, skip, first, second)
            }
            async readBatch(skip: bool, first: int, second: int): Batch {
                let items = await materialize(seed, skip, first, second)
                Batch { page = Page { items = items } }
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
        actor Worker { Handle(message: Request): int { message.first } }
        async fn relay(marker: int, message: Request): int { await Invoke<Worker>(message) }
        """;

    private const string ReadBatch = """
        let batch = using reader = openReader(message.readOpen, message.readCleanup) { await reader.readBatch(message.skip, message.first, message.second) }
        """;
    private const string ReadList = """
        let items = using reader = openReader(message.readOpen, message.readCleanup) { await reader.readList(message.skip, message.first, message.second) }
        """;
    private const string Loop = """
        for item in batch.page.items {
            using writer = openWriter(item, message.writeCleanup) {
                await writer.write(item, message.reject)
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
    public async Task MaterializedRecordFieldOutlivesItsReaderBeforeOrdinaryRelay()
    {
        const string path = "batch-record-relay.ds";
        var control = DSharpCompiler.Compile(Module + Handler("BareList", ReadList,
            Loop.Replace("batch.page.items", "items", StringComparison.Ordinal)), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0 && control.RequiresRuntime,
            $"Expected a checked bare-list relay: {string.Join("; ", control.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(Module + Handler("DirectCaller", result: Direct) + Handler("RelayCaller"), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected the checked record field in both entries: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Handler("Bad", loop: Loop.Replace("batch.page.items", "message.fallback.items", StringComparison.Ordinal)),
            Handler("Bad", ReadBatch + "\nlet items = batch.page.items",
                Loop.Replace("batch.page.items", "items", StringComparison.Ordinal)),
            Handler("Bad", ReadBatch + "\n" + ReadBatch.Replace("let batch", "let newer", StringComparison.Ordinal)),
            Handler("Bad", loop: Loop.Replace("batch.page.items", "uncheckedItems(batch.page)", StringComparison.Ordinal)),
            Handler("Bad", loop: Loop.Replace("await writer.write(item, message.reject)",
                "let ignored = await Invoke<Worker>(message)\n ()", StringComparison.Ordinal)),
            Handler("Bad", result: "await relay(2, message with { first = message.first })"),
            Handler("Bad", result: "await relay(identity(2), message)")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(Module + source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected located DS2047 for unchecked record iteration: {string.Join("; ", result.Diagnostics)}");
        }

        var callers = new[] { "DirectCaller", "RelayCaller" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-batch-record-relay-");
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
            Assert.Contains("batch record relay passed", output);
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
            throw new TimeoutException("Generated batch record relay host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated batch record relay host failed: {output}");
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
                    // An empty reader result skips the writer even with faulting inputs.
                    await Accept(handle, Request(skip: true, first: 0, second: 0, writeCleanup: 1));
                    // The reader materializes 42 from input 2. Rejecting 2 proves the writer used that result.
                    await Accept(handle, Request());

                    await Reject<DivideByZeroException>(handle, Request(readOpen: 0, readCleanup: 1));
                    await Reject<DivideByZeroException>(handle, Request(first: 0));
                    await Reject<OverflowException>(handle, Request(second: 0, readCleanup: 1));
                    await Reject<DivideByZeroException>(handle, Request(second: 0));
                    await Reject<DivideByZeroException>(handle, Request(reject: 42));
                    await Reject<OverflowException>(handle, Request(reject: 42, writeCleanup: 1));
                    await Reject<OverflowException>(handle, Request(second: 0, writeCleanup: 1));
                }
                Console.WriteLine("batch record relay passed");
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
