using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class PerItemResourceEarlyReturnTests
{
    private const string Module = """
        module Demo
        type Item { readDivisor: int
            readCleanup: int
            writeDivisor: int
            writeCleanup: int
            reason: string }
        type Request { items: List<Item>
            value: int }
        fn item(readDivisor: int, readCleanup: int, writeDivisor: int, writeCleanup: int, reason: string): Item {
            Item { readDivisor = readDivisor
                readCleanup = readCleanup
                writeDivisor = writeDivisor
                writeCleanup = writeCleanup
                reason = reason }
        }
        fn empty(): Request { Request { items = []
            value = 7 } }
        fn batch(first: Item, second: Item, third: Item): Request { Request { items = [first, second, third]
            value = 7 } }
        fn identity(value: int): int { value }
        fn arbitrary(reason: string): Result<int, string> { Error(reason) }
        fn answer(): Result<int, string> { Success(42) }
        fn carriesError(result: Result<int, string>, expected: string): bool {
            match result {
                Success(_) => false
                Error(reason) => reason == expected
            }
        }
        async fn later(value: int): int { value }
        resource Reader(cleanup: int) {
            async read(divisor: int): int { 84 / await later(divisor) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        resource Writer(seed: int, cleanup: int) {
            async write(value: int): Unit {
                let checked = seed / await later(value)
                ()
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openWriter(divisor: int, cleanup: int): Writer { Writer(84 / divisor, cleanup) }
        actor Worker { Handle(message: Request): Result<int, string> { Success(message.value) } }
        async fn relay(message: Request): Result<int, string> { await Invoke<Worker>(message) }
        """;

    private const string Read = "let value = using reader = Reader(item.readCleanup) { await reader.read(item.readDivisor) }";
    private const string Write = "using writer = openWriter(item.writeDivisor, item.writeCleanup) { await writer.write(value) }";
    private const string Stop = "return Error(item.reason)";

    private static string Actor(string name, string selection, string result = "await Invoke<Worker>(message)", string read = Read) => $$"""

        actor {{name}} { Handle(message: Request): Result<int, string> {
            for item in message.items {
                {{read}}
                {{selection}}
            }
            {{result}}
        } }
        """;

    [Fact]
    public async Task CompletedReadCanEndBatchBeforeWriterOrLaterItem()
    {
        const string path = "per-item-resource-early-return.ds";
        var condition = $"if value < 0 {{ {Stop} }} else {{ {Write} }}";
        var control = DSharpCompiler.Compile(Module + Actor("Control", condition.Replace(Stop, "()", StringComparison.Ordinal)), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0 && control.RequiresRuntime,
            $"Expected skip-arm control acceptance: {string.Join("; ", control.Diagnostics)}");
        var direct = DSharpCompiler.Compile(Module + Actor("Direct", condition), path);
        Assert.True(direct.CSharp is not null && direct.Diagnostics.Count == 0 && direct.RequiresRuntime,
            $"Expected early-return acceptance: {string.Join("; ", direct.Diagnostics)}");
        var reversed = $"if value >= 0 {{ {Write} }} else {{ {Stop} }}";
        var compiled = DSharpCompiler.Compile(Module + Actor("Direct", condition) +
            Actor("Relayed", reversed, "await relay(message)"), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        var callers = new[] { "Direct", "Relayed" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        (string Actor, string Code)[] invalid =
        [
            (Actor("Bad", condition.Replace("value < 0", "identity(value) < 0", StringComparison.Ordinal)), "DS2047"),
            (Actor("Bad", condition.Replace("Error(item.reason)", "arbitrary(item.reason)", StringComparison.Ordinal)), "DS2047"),
            (Actor("Bad", condition.Replace(Write, "()", StringComparison.Ordinal)), "DS2047"),
            (Actor("Bad", condition.Replace("Error(item.reason)", "await Invoke<Worker>(message)", StringComparison.Ordinal)), "DS2047"),
            (Actor("Bad", condition, "await Invoke<Worker>(Request { items = []\n value = value })"), "DS2007"),
            (Actor("Bad", condition, read: Read + "\nlet uncheckedValue = identity(value)"), "DS2047")
        ];
        foreach (var (actor, code) in invalid)
        {
            var rejected = DSharpCompiler.Compile(Module + actor, path);
            Assert.Null(rejected.CSharp);
            Assert.True(rejected.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code} in batch early return: {string.Join("; ", rejected.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-per-item-resource-early-return-");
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
            Assert.Contains("batch early return passed", output);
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
            throw new TimeoutException("Generated batch early return host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated batch early return host failed: {output}");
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
            static object Call(string name, params object[] values) => Find(name).Invoke(null, values)!;
            static object Item(int readDivisor = 2, int readCleanup = 0, int writeDivisor = 1,
                int writeCleanup = 0, string reason = "") =>
                Call("item", readDivisor, readCleanup, writeDivisor, writeCleanup, reason);
            static object Batch(object first, object second, object third) => Call("batch", first, second, third);
            static Task Start(MethodInfo handle, object request, Dispatcher dispatcher) =>
                (Task)handle.Invoke(null, [dispatcher, request])!;
            static object Result(Task task) => task.GetType().GetProperty("Result")!.GetValue(task)!;
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static async Task Main()
            {
                string[] methods = [CALLER_METHODS];
                var healthy = Item();
                var stop = Item(readDivisor: -2, writeDivisor: 0, reason: "business rejection");
                var laterFault = Item(readDivisor: 0, readCleanup: 1);
                foreach (var name in methods)
                {
                    var handle = Find(name);
                    await Accept(handle, Call("empty"));
                    await Accept(handle, Batch(healthy, Item(readDivisor: 3), healthy));
                    await StopBeforeInvoke(handle, Batch(stop, laterFault, laterFault));
                    await StopBeforeInvoke(handle, Batch(healthy, stop, laterFault));

                    await Reject<OverflowException>(handle, Batch(Item(readDivisor: -2, readCleanup: 1), laterFault, healthy));
                    await Reject<OverflowException>(handle, Batch(Item(writeCleanup: 1), stop, healthy));
                    await Reject<DivideByZeroException>(handle, Batch(healthy, Item(writeDivisor: 0, writeCleanup: 1), stop));
                    await Reject<DivideByZeroException>(handle, Batch(Item(readDivisor: 0), stop, healthy));
                }
                Console.WriteLine("batch early return passed");
            }

            static async Task Accept(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var task = Start(handle, request, dispatcher);
                await dispatcher.Entered.Task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 1 && !task.IsCompleted, "the successful batch must await one Invoke");
                var answer = Call("answer");
                dispatcher.Reply.SetResult(answer);
                await task.WaitAsync(Timeout);
                Require(ReferenceEquals(Result(task), answer), "Invoke result identity must be preserved");
            }

            static async Task StopBeforeInvoke(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var task = Start(handle, request, dispatcher);
                await task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0 && (bool)Call("carriesError", Result(task), "business rejection"),
                    "the batch must return its business error before Invoke");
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
                    throw new Exception("Invoke must preserve the original request and target");
                Entered.SetResult();
                return (TResult)await Reply.Task;
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
