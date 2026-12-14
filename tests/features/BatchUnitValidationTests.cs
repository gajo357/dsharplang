using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class BatchUnitValidationTests
{
    private const string Module = """
        module Demo
        type Entry { divisor: int
            readCleanup: int
            validateOpen: int
            validateDivisor: int
            validateCleanup: int
            writeOpen: int
            writeCleanup: int
            expected: int
            decline: bool
            reason: string }
        type Request { entries: List<Entry> }
        type ValidationFailure { detail: string }
        fn entry(divisor: int, readCleanup: int, validateOpen: int, validateDivisor: int, validateCleanup: int,
            writeOpen: int, writeCleanup: int, expected: int, decline: bool, reason: string): Entry {
            Entry { divisor = divisor
                readCleanup = readCleanup
                validateOpen = validateOpen
                validateDivisor = validateDivisor
                validateCleanup = validateCleanup
                writeOpen = writeOpen
                writeCleanup = writeCleanup
                expected = expected
                decline = decline
                reason = reason }
        }
        fn empty(): Request { Request { entries = [] } }
        fn pair(first: Entry, second: Entry): Request { Request { entries = [first, second] } }
        fn triple(first: Entry, second: Entry, third: Entry): Request { Request { entries = [first, second, third] } }
        fn reply(): Result<int, ValidationFailure> { Success(9) }
        fn isDeclined(result: Result<int, ValidationFailure>, expected: string): bool {
            match result {
                Success(_) => false
                Error(failure) => failure.detail == expected
            }
        }
        fn uncheckedValidation(reason: string): Result<Unit, ValidationFailure> { Error(ValidationFailure { detail = reason }) }
        fn identity(value: int): int { value }
        async fn later(value: int): int { value }
        resource Reader(cleanup: int) {
            async read(divisor: int): int { 84 / await later(divisor) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        resource Validator(seed: int, cleanup: int) {
            async check(divisor: int, decline: bool, reason: string): Result<Unit, ValidationFailure> {
                let normalized = seed / await later(divisor)
                let valid = if normalized > 0 { 1 } else { 0 }
                let checked = 1 / valid
                if decline { Error(ValidationFailure { detail = reason }) } else { Success() }
            }
            async checkOther(reason: string): Result<Unit, string> { Error(reason) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openValidator(seed: int, divisor: int, cleanup: int): Validator { Validator(seed / divisor, cleanup) }
        resource Writer(seed: int, cleanup: int) {
            async put(expected: int): Unit {
                let valid = if seed == expected { 1 } else { 0 }
                let checked = 1 / await later(valid)
                ()
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openWriter(value: int, divisor: int, cleanup: int): Writer { Writer(value / divisor, cleanup) }
        actor Worker { Handle(message: Request): Result<int, ValidationFailure> { Success(42) } }
        async fn relay(marker: int, message: Request): Result<int, ValidationFailure> { await Invoke<Worker>(message) }
        """;

    private const string Read = "using reader = Reader(item.readCleanup) { await reader.read(item.divisor) }";
    private const string Check = "await validator.check(item.validateDivisor, item.decline, item.reason)";
    private const string Validation = "using validator = openValidator(seed, item.validateOpen, item.validateCleanup) { (" + Check + ")? }";
    private const string Prepare = "let seed = " + Read + "\n" + Validation;
    private const string Operation = "await writer.put(item.expected)";
    private const string Write = "using writer = openWriter(seed, item.writeOpen, item.writeCleanup) { " + Operation + " }";
    private const string Direct = "await Invoke<Worker>(message)";

    private static string Handler(string name, string preparation = Prepare, string write = Write,
        string result = "await relay(2, message)") => $$"""

        actor {{name}} { Handle(message: Request): Result<int, ValidationFailure> {
            for item in message.entries {
                {{preparation}}
                {{write}}
            }
            {{result}}
        } }
        """;

    [Fact]
    public async Task UnitValidationPreservesTheReaderValueBeforeEachWrite()
    {
        const string path = "batch-unit-validation.ds";
        var controls = DSharpCompiler.Compile(Module + Handler("DirectControl", "let seed = " + Read, result: Direct) +
            Handler("RelayControl", "let seed = " + Read), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0 && controls.RequiresRuntime,
            $"Expected reader/writer controls: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(Module + Handler("DirectCaller", result: Direct) + Handler("RelayCaller"), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected per-item Unit validation: {string.Join("; ", compiled.Diagnostics)}");
        var callers = new[] { "DirectCaller", "RelayCaller" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        (string Source, string Code)[] rejected =
        [
            (Handler("Bad", "let seed = " + Read + "\nuncheckedValidation(item.reason)?"), "DS2047"),
            (Handler("Bad", Validation.Replace("seed,", "item.expected,", StringComparison.Ordinal) + "\nlet seed = " + Read), "DS2047"),
            (Handler("Bad", Prepare + "\nlet extra = identity(seed)"), "DS2047"),
            (Handler("Bad", Prepare.Replace("await validator.check", "validator.check", StringComparison.Ordinal)), "DS2041"),
            (Handler("Bad", Prepare.Replace(Check, "await validator.checkOther(item.reason)", StringComparison.Ordinal)), "DS2025"),
            (Handler("Bad", Prepare.Replace("openValidator(seed,", "openValidator(identity(seed),", StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", write: Write.Replace(Operation,
                "let ignored = await Invoke<Worker>(message)\n " + Operation, StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", result: "await relay(2, message with { entries = [] })"), "DS2047"),
            (Handler("Bad", result: "await relay(identity(2), message)"), "DS2047")
        ];
        foreach (var (source, code) in rejected)
        {
            var result = DSharpCompiler.Compile(Module + source, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code} in per-item Unit validation: {string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-batch-unit-validation-");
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
            Assert.Contains("Batch Unit validation passed", output);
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
            throw new TimeoutException("Generated batch Unit validation host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated batch Unit validation host failed: {output}");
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
            static object Entry(int divisor = 2, int readCleanup = 0, int validateOpen = 1,
                int validateDivisor = 2, int validateCleanup = 0, int writeOpen = 1, int writeCleanup = 0,
                int expected = 42, bool decline = false, string reason = "unused") =>
                Call("entry", divisor, readCleanup, validateOpen, validateDivisor, validateCleanup,
                    writeOpen, writeCleanup, expected, decline, reason);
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
                    var normal = Entry();
                    var refused = Entry(writeOpen: 0, decline: true, reason: "second item refusal");
                    var laterFault = Entry(divisor: 0);
                    await Accept(handle, Call("empty"));
                    await Accept(handle, Call("pair", normal, Entry(divisor: 3, validateDivisor: 1, expected: 28)));

                    var batch = Call("triple", normal, refused, laterFault);
                    var dispatcher = new Dispatcher(batch);
                    var stopped = Start(handle, batch, dispatcher);
                    await stopped.WaitAsync(Timeout);
                    Require(dispatcher.Calls == 0 && (bool)Call("isDeclined", Result(stopped), "second item refusal"),
                        "the second refusal must skip its writer, the faulting third item, and Invoke");

                    await Reject<OverflowException>(handle, Call("pair", Entry(writeCleanup: 1), laterFault));
                    await Reject<OverflowException>(handle, Call("pair", Entry(readCleanup: 1, validateOpen: 0), normal));
                    await Reject<OverflowException>(handle, Call("pair", Entry(divisor: 0, readCleanup: 1), normal));
                    await Reject<DivideByZeroException>(handle, Call("pair", Entry(validateOpen: 0, validateCleanup: 1), normal));
                    await Reject<DivideByZeroException>(handle, Call("pair", Entry(validateDivisor: 0), normal));
                    await Reject<OverflowException>(handle, Call("pair", normal, Entry(validateCleanup: 1, writeOpen: 0, decline: true)));
                    await Reject<OverflowException>(handle, Call("pair", Entry(validateCleanup: 1, writeOpen: 0), normal));
                    await Reject<OverflowException>(handle, Call("pair", Entry(writeCleanup: 1, expected: 41), normal));
                }
                Console.WriteLine("Batch Unit validation passed");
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
