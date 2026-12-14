using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class BatchItemProjectionTests
{
    private const string Module = """
        module Demo
        type Item { divisor: int
            limit: int
            expected: int
            readCleanup: int
            validationOpen: int
            validationCleanup: int
            writerOpen: int
            writerCleanup: int
            decline: bool }
        type Request { items: List<Item> }
        type Input { amount: int
            expected: int }
        fn item(divisor: int, limit: int, expected: int, readCleanup: int, validationOpen: int,
            validationCleanup: int, writerOpen: int, writerCleanup: int, decline: bool): Item {
            Item { divisor = divisor
                limit = limit
                expected = expected
                readCleanup = readCleanup
                validationOpen = validationOpen
                validationCleanup = validationCleanup
                writerOpen = writerOpen
                writerCleanup = writerCleanup
                decline = decline }
        }
        fn empty(): Request { Request { items = [] } }
        fn pair(first: Item, second: Item): Request { Request { items = [first, second] } }
        fn reply(): Result<int, string> { Success(9) }
        fn isRefusal(result: Result<int, string>): bool {
            match result {
                Success(_) => false
                Error(message) => message == "limit refused"
            }
        }
        fn unchecked(value: int): int { value }
        async fn later(value: int): int { value }
        resource Reader(cleanup: int) {
            async read(divisor: int): int { 84 / await later(divisor) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        resource Validator(input: Input, cleanup: int) {
            async check(decline: bool): Result<Unit, string> {
                let valid = if input.amount == input.expected { 1 } else { 0 }
                let checked = 1 / await later(valid)
                if decline { Error("limit refused") } else { Success() }
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn validator(input: Input, divisor: int, cleanup: int): Validator {
            let checked = 1 / divisor
            Validator(input, cleanup)
        }
        resource Writer(amount: int, cleanup: int) {
            async write(expected: int): Unit {
                let valid = if amount == expected { 1 } else { 0 }
                let checked = 1 / await later(valid)
                ()
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn writer(amount: int, divisor: int, cleanup: int): Writer {
            let checked = 1 / divisor
            Writer(amount, cleanup)
        }
        actor Worker { Handle(message: Request): Result<int, string> { Success(42) } }
        async fn relay(marker: int, message: Request): Result<int, string> { await Invoke<Worker>(message) }
        """;

    private const string Read = "let raw = using reader = Reader(item.readCleanup) { await reader.read(item.divisor) }";
    private const string Projection = """
        let amount = if raw > item.limit { item.limit } else { raw }
        let input = Input { amount = amount
            expected = item.expected }
        """;
    private const string Check = "using owned = validator(input, item.validationOpen, item.validationCleanup) { (await owned.check(item.decline))? }";
    private const string WriteOperation = "await owned.write(input.expected)";
    private const string Write = "using owned = writer(input.amount, item.writerOpen, item.writerCleanup) { " + WriteOperation + " }";
    private const string Direct = "await Invoke<Worker>(message)";

    private static string Caller(string name, string read = Read, string projection = Projection, string write = Write,
        string entry = "await relay(2, message)") => $$"""

        actor {{name}} { Handle(message: Request): Result<int, string> {
            for item in message.items {
                {{read}}
                {{projection}}
                {{Check}}
                {{write}}
            }
            {{entry}}
        } }
        """;

    [Fact]
    public async Task DerivedInputsFeedBothResourcesAfterEachReaderReleases()
    {
        const string path = "batch-item-projection.ds";
        var compiled = DSharpCompiler.Compile(Module + Caller("DirectCaller", entry: Direct) + Caller("RelayCaller"), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected checked per-item projection: {string.Join("; ", compiled.Diagnostics)}");

        string[] rejected =
        [
            Caller("Bad", read: "let early = item.limit\n" + Read, entry: Direct),
            Caller("Bad", projection: Projection.Replace("raw > item.limit", "unchecked(raw) > item.limit", StringComparison.Ordinal)),
            Caller("Bad", projection: Projection.Replace("raw > item.limit", "await later(raw) > item.limit", StringComparison.Ordinal), entry: Direct),
            Caller("Bad", write: Write.Replace(WriteOperation, "let ignored = await Invoke<Worker>(message)\n " + WriteOperation, StringComparison.Ordinal)),
            Caller("Bad", entry: "await relay(2, message with { items = [] })"),
            Caller("Bad", entry: "await relay(unchecked(2), message)")
        ];
        foreach (var source in rejected)
        {
            var result = DSharpCompiler.Compile(Module + source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected a located ownership or relay diagnostic: {string.Join("; ", result.Diagnostics)}");
        }

        var callers = new[] { "DirectCaller", "RelayCaller" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-batch-item-projection-");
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
            Assert.Contains("Batch projection passed", output);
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
            throw new TimeoutException("Generated batch projection host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated batch projection host failed: {output}");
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
            static object Item(int divisor = 2, int limit = 40, int expected = 40, int readCleanup = 0,
                int validationOpen = 1, int validationCleanup = 0, int writerOpen = 1, int writerCleanup = 0,
                bool decline = false) =>
                Call("item", divisor, limit, expected, readCleanup, validationOpen, validationCleanup, writerOpen, writerCleanup, decline);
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
                    var capped = Item();
                    var unchanged = Item(divisor: 3, expected: 28);
                    var laterFault = Item(divisor: 0);
                    await Accept(handle, Call("empty"));
                    await Accept(handle, Call("pair", capped, unchanged));

                    var refused = Call("pair", Item(writerOpen: 0, decline: true), laterFault);
                    var dispatcher = new Dispatcher(refused);
                    var stopped = Start(handle, refused, dispatcher);
                    await stopped.WaitAsync(Timeout);
                    Require(dispatcher.Calls == 0 && (bool)Call("isRefusal", Result(stopped)),
                        "validation must receive the projection and return its typed error before writing, advancing or waiting");

                    await Reject<OverflowException>(handle, Call("pair", Item(readCleanup: 1, validationOpen: 0), capped));
                    await Reject<OverflowException>(handle, Call("pair", Item(validationCleanup: 1, writerOpen: 0, decline: true), laterFault));
                    await Reject<OverflowException>(handle, Call("pair", Item(writerCleanup: 1), laterFault));
                    await Reject<DivideByZeroException>(handle, Call("pair", Item(writerOpen: 0), capped));
                }
                Console.WriteLine("Batch projection passed");
            }

            static async Task Accept(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await dispatcher.Entered.Task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 1 && !pending.IsCompleted, "the Handle must await exactly one Invoke");
                var reply = Call("reply");
                dispatcher.Reply.SetResult(reply);
                await pending.WaitAsync(Timeout);
                Require(ReferenceEquals(Result(pending), reply), "the Handle must return the exact Invoke result");
            }

            static async Task Reject<T>(MethodInfo handle, object request) where T : Exception
            {
                var dispatcher = new Dispatcher(request);
                try { await Start(handle, request, dispatcher).WaitAsync(Timeout); throw new Exception("expected a scoped fault"); }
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
                    throw new Exception("Invoke must forward the original request and route");
                Entered.SetResult();
                return (TResult)await Reply.Task;
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
