using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class TupleReaderRelayTests
{
    private const string Module = """
        module Demo
        type Request { primary: bool
            primaryFault: int
            backupFault: int
            readCleanup: int
            writeOpen: int
            writeCleanup: int
            expected: int
            decline: bool }
        fn request(primary: bool, primaryFault: int, backupFault: int, readCleanup: int,
            writeOpen: int, writeCleanup: int, expected: int, decline: bool): Request {
            Request { primary = primary
                primaryFault = primaryFault
                backupFault = backupFault
                readCleanup = readCleanup
                writeOpen = writeOpen
                writeCleanup = writeCleanup
                expected = expected
                decline = decline }
        }
        fn reply(): Result<int, string> { Success(42) }
        fn isDeclined(result: Result<int, string>): bool {
            match result {
                Success(_) => false
                Error(reason) => reason == "writer declined"
            }
        }
        fn identity(flag: bool): bool { flag }
        async fn later(value: int): int { value }
        resource PrimaryReader(cleanup: int) {
            async read(divisor: int): (int, (int, int)) { (84 / await later(divisor), (2, 3)) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        resource BackupReader(cleanup: int) {
            async read(divisor: int): (int, (int, int)) { (120 / await later(divisor), (5, 7)) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        resource Writer(value: int, cleanup: int) {
            async put(low: int, high: int, expected: int, decline: bool): Result<Unit, string> {
                let pairMatches = if expected == 42 { low == 2 && high == 3 } else { low == 5 && high == 7 }
                let checked = 1 / await later(if value == expected && pairMatches { 1 } else { 0 })
                if decline { Error("writer declined") } else { Success() }
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openWriter(value: int, divisor: int, cleanup: int): Writer { Writer(value / divisor, cleanup) }
        actor Worker { Handle(message: Request): Result<int, string> { Success(message.expected) } }
        async fn relay(marker: int, message: Request): Result<int, string> { await Invoke<Worker>(message) }
        """;

    private const string Primary = "using reader = PrimaryReader(message.readCleanup) { await reader.read(message.primaryFault) }";
    private const string Backup = "using reader = BackupReader(message.readCleanup) { await reader.read(message.backupFault) }";
    private const string Conditional = "if message.primary { " + Primary + " } else { " + Backup + " }";

    private static string Handler(string name, string selection, string result = "await relay(2, message)") => $$"""

        actor {{name}} { Handle(message: Request): Result<int, string> {
            let (value, (low, high)) = {{selection}}
            using writer = openWriter(value, message.writeOpen, message.writeCleanup) {
                (await writer.put(low, high, message.expected, message.decline))?
            }
            {{result}}
        } }
        """;

    [Fact]
    public async Task CompletedReaderTuplePassesNestedValuesToWriterBeforeOrdinaryRelay()
    {
        const string path = "tuple-reader-relay.ds";
        const string direct = "await Invoke<Worker>(message)";
        var controls = DSharpCompiler.Compile(Module +
            Handler("DirectFixed", Primary, direct) + Handler("DirectConditional", Conditional, direct), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0 && controls.RequiresRuntime,
            $"Expected direct control acceptance: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(Module +
            Handler("FixedCaller", Primary) + Handler("ConditionalCaller", Conditional), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected tuple reader relay acceptance: {string.Join("; ", compiled.Diagnostics)}");
        var callers = new[] { "FixedCaller", "ConditionalCaller" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        (string Source, string Code)[] rejected =
        [
            (Handler("Bad", Conditional.Replace("if message.primary", "if identity(message.primary)", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", "(42, (2, 3))"), "DS2047"),
            (Handler("Bad", Conditional.Replace(Backup, "(42, (2, 3))", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", Conditional.Replace("await reader.read", "reader.read", StringComparison.Ordinal)), "DS2041"),
            (Handler("Bad", Conditional.Replace("await reader.read(message.primaryFault)",
                "let ignored = await Invoke<Worker>(message)\n await reader.read(message.primaryFault)", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", Conditional, "await relay(2, message with { expected = value })"), "DS2047"),
            (Handler("Bad", Primary, "await relay(low, message)"), "DS2047")
        ];
        foreach (var (source, code) in rejected)
        {
            var result = DSharpCompiler.Compile(Module + source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code} for unchecked tuple relay: {string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-tuple-reader-relay-");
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
            Assert.Contains("Tuple reader relay passed", output);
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
            throw new TimeoutException("Generated tuple reader relay host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated tuple reader relay host failed: {output}");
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
            static object Request(bool primary = true, int primaryFault = 2, int backupFault = 0,
                int readCleanup = 0, int writeOpen = 1, int writeCleanup = 0, int expected = 42, bool decline = false) =>
                Call("request", primary, primaryFault, backupFault, readCleanup, writeOpen, writeCleanup, expected, decline);
            static Task Start(MethodInfo handle, object request, Dispatcher dispatcher) =>
                (Task)handle.Invoke(null, [dispatcher, request])!;
            static object Result(Task task) => task.GetType().GetProperty("Result")!.GetValue(task)!;
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static async Task Main()
            {
                string[] names = [CALLER_METHODS];
                for (var index = 0; index < names.Length; index++)
                {
                    var handle = Find(names[index]);
                    await Accept(handle, Request());
                    var usesSelection = index == 1;
                    if (usesSelection)
                        await Accept(handle, Request(primary: false, primaryFault: 0, backupFault: 3, expected: 40));

                    var businessRequest = usesSelection
                        ? Request(primary: false, primaryFault: 0, backupFault: 3, expected: 40, decline: true)
                        : Request(decline: true);
                    var dispatcher = new Dispatcher(businessRequest);
                    var business = Start(handle, businessRequest, dispatcher);
                    await business.WaitAsync(Timeout);
                    Require(dispatcher.Calls == 0 && (bool)Call("isDeclined", Result(business)),
                        "the typed writer refusal must return after release and before Invoke");

                    await Reject<DivideByZeroException>(handle, Request(primaryFault: 0));
                    await Reject<OverflowException>(handle, Request(primaryFault: 0, readCleanup: 1));
                    await Reject<OverflowException>(handle, Request(readCleanup: 1, writeOpen: 0));
                    if (usesSelection)
                    {
                        await Reject<DivideByZeroException>(handle, Request(primary: false));
                        await Reject<OverflowException>(handle, Request(primary: false, backupFault: 3, readCleanup: 1, writeOpen: 0));
                    }
                    await Reject<DivideByZeroException>(handle, Request(writeOpen: 0, writeCleanup: 1));
                    await Reject<OverflowException>(handle, Request(writeCleanup: 1, decline: true));
                }
                Console.WriteLine("Tuple reader relay passed");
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
