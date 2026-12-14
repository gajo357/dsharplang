using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class UnitScopeRelayTests
{
    private const string Module = """
        module Demo
        type Request { readDivisor: int
            readCleanup: int
            validateOpen: int
            validateDivisor: int
            validateCleanup: int
            writeDivisor: int
            writeCleanup: int
            expected: int
            decline: bool }
        fn request(readDivisor: int, readCleanup: int, validateOpen: int, validateDivisor: int,
            validateCleanup: int, writeDivisor: int, writeCleanup: int, expected: int, decline: bool): Request {
            Request { readDivisor = readDivisor
                readCleanup = readCleanup
                validateOpen = validateOpen
                validateDivisor = validateDivisor
                validateCleanup = validateCleanup
                writeDivisor = writeDivisor
                writeCleanup = writeCleanup
                expected = expected
                decline = decline }
        }
        fn identity(value: int): int { value }
        fn uncheckedUnit(value: int): Unit { () }
        fn reply(): Result<int, string> { Success(42) }
        fn isDeclined(result: Result<int, string>): bool {
            match result {
                Success(_) => false
                Error(reason) => reason == "validation declined"
            }
        }
        async fn later(value: int): int { value }
        resource Reader(seed: int, cleanup: int) {
            async read(divisor: int): int { seed / await later(divisor) }
            async list(divisor: int): List<int> { [seed / await later(divisor)] }
            async validate(divisor: int, expected: int, decline: bool): Result<Unit, string> {
                let value = seed / await later(divisor)
                let valid = if seed == expected { 1 } else { 0 }
                let required = value / valid
                if decline { Error("validation declined") } else { Success() }
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openValidator(value: int, divisor: int, cleanup: int): Reader { Reader(value / divisor, cleanup) }
        resource Writer(seed: int, cleanup: int) {
            async put(value: int, expected: int): Unit {
                let valid = if seed == expected && value == expected { 1 } else { 0 }
                let checked = 1 / await later(valid)
                ()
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

    private const string Read = "let value = using reader = Reader(84, message.readCleanup) { await reader.read(message.readDivisor) }";
    private const string Validation = "(await validator.validate(message.validateDivisor, message.expected, message.decline))?";
    private const string Validate = "using validator = openValidator(value, message.validateOpen, message.validateCleanup) { " + Validation + " }";
    private const string Operation = "await writer.put(value, message.expected)";
    private const string Write = "using writer = openWriter(value, message.writeDivisor, message.writeCleanup) { " + Operation + " }";

    private static string Handler(string name, string read = Read, string validate = Validate, string write = Write,
        string result = "await relay(2, message)") => $$"""

        actor {{name}} { Handle(message: Request): Result<int, string> {
            {{read}}
            {{validate}}
            {{write}}
            {{result}}
        } }
        """;

    [Fact]
    public async Task CheckedUnitValidationFinishesBeforeWriterAndOrdinaryRelay()
    {
        const string path = "unit-scope-relay.ds";
        var direct = Handler("Direct", result: "await Invoke<Worker>(message)");
        var control = DSharpCompiler.Compile(Module + direct, path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0 && control.RequiresRuntime,
            $"Expected direct control acceptance: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(Module + direct + Handler("Relayed"), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected Unit scope relay acceptance: {string.Join("; ", compiled.Diagnostics)}");
        var callers = new[] { "Direct", "Relayed" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        const string list = "let items = using reader = Reader(84, message.readCleanup) { await reader.list(message.readDivisor) }";
        var validateInput = Validate.Replace("value", "message.expected", StringComparison.Ordinal);
        var loop = "for item in items { " + Write.Replace("value", "item", StringComparison.Ordinal) + " }";
        var directLoop = DSharpCompiler.Compile(Module + Handler("DirectLoop", list, validateInput, loop,
            "await Invoke<Worker>(message)"), path);
        Assert.True(directLoop.CSharp is not null && directLoop.Diagnostics.Count == 0,
            string.Join("; ", directLoop.Diagnostics));

        (string Handler, string Code)[] rejectedSources =
        [
            (Handler("Bad", read: "let value = identity(message.readDivisor)"), "DS2047"),
            (Handler("Bad", read: Read.Replace("await reader.read", "reader.read", StringComparison.Ordinal)), "DS2041"),
            (Handler("Bad", validate: "uncheckedUnit(value)"), "DS2047"),
            (Handler("Bad", validate: Validate.Replace("openValidator(value,", "openValidator(identity(value),", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", validate: Validate.Replace("await validator.validate", "validator.validate", StringComparison.Ordinal)), "DS2041"),
            (Handler("Bad", read: Read + "\nlet uncheckedValue = identity(value)"), "DS2047"),
            (Handler("Bad", validate: Validate.Replace(Validation, "let ignored = await Invoke<Worker>(message)\n ()", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", result: "await relay(2, message with { expected = value })"), "DS2047"),
            (Handler("Bad", result: "await relay(identity(2), message)"), "DS2047"),
            (Handler("Bad", read: Validate.Replace("value", "message.expected", StringComparison.Ordinal)
                .Replace("validator", "preflight", StringComparison.Ordinal), validate: validateInput,
                write: Write.Replace("value", "message.expected", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", list, validateInput, loop), "DS2047")
        ];
        foreach (var (handler, code) in rejectedSources)
        {
            var rejected = DSharpCompiler.Compile(Module + handler, path);
            Assert.Null(rejected.CSharp);
            Assert.True(rejected.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code} in Unit scope relay: {string.Join("; ", rejected.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-unit-scope-relay-");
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
            Assert.Contains("Unit scope relay passed", output);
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
            throw new TimeoutException("Generated Unit scope relay host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated Unit scope relay host failed: {output}");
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
            static object Request(int readDivisor = 2, int readCleanup = 0, int validateOpen = 1, int validateDivisor = 2,
                int validateCleanup = 0, int writeDivisor = 1, int writeCleanup = 0, int expected = 42, bool decline = false) =>
                Call("request", readDivisor, readCleanup, validateOpen, validateDivisor, validateCleanup,
                    writeDivisor, writeCleanup, expected, decline);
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
                    await Accept(handle, Request(readDivisor: 3, expected: 28));
                    var businessRequest = Request(writeDivisor: 0, decline: true);
                    var declined = new Dispatcher(businessRequest);
                    var business = Start(handle, businessRequest, declined);
                    await business.WaitAsync(Timeout);
                    Require(declined.Calls == 0 && (bool)Call("isDeclined", Result(business)),
                        "the typed validation error must propagate after release and before Invoke");

                    await Reject<DivideByZeroException>(handle, Request(readDivisor: 0));
                    await Reject<OverflowException>(handle, Request(readCleanup: 1, validateOpen: 0));
                    await Reject<DivideByZeroException>(handle, Request(validateOpen: 0, validateCleanup: 1));
                    await Reject<DivideByZeroException>(handle, Request(validateDivisor: 0));
                    await Reject<OverflowException>(handle, Request(validateCleanup: 1, writeDivisor: 0));
                    await Reject<OverflowException>(handle, Request(validateCleanup: 1, decline: true));
                    await Reject<DivideByZeroException>(handle, Request(writeDivisor: 0, writeCleanup: 1));
                    await Reject<DivideByZeroException>(handle, Request(writeDivisor: 2));
                    await Reject<OverflowException>(handle, Request(writeDivisor: 2, writeCleanup: 1));
                }
                Console.WriteLine("Unit scope relay passed");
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
