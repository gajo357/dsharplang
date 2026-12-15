using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class DirectReturnGuardTests
{
    private const string Module = """
        module Demo
        type Request { divisor: int
            readCleanup: int
            validateOpen: int
            validateInput: int
            validateCleanup: int
            writeOpen: int
            writeCleanup: int
            expected: int
            reason: string }
        fn request(divisor: int, readCleanup: int, validateOpen: int, validateInput: int, validateCleanup: int,
            writeOpen: int, writeCleanup: int, expected: int, reason: string): Request {
            Request { divisor = divisor
                readCleanup = readCleanup
                validateOpen = validateOpen
                validateInput = validateInput
                validateCleanup = validateCleanup
                writeOpen = writeOpen
                writeCleanup = writeCleanup
                expected = expected
                reason = reason }
        }
        fn reply(): Result<int, string> { Success(9) }
        fn isReadValue(result: Result<int, string>, expected: int): bool {
            match result {
                Success(value) => value == expected
                Error(_) => false
            }
        }
        fn isDeclined(result: Result<int, string>, expected: string): bool {
            match result {
                Success(_) => false
                Error(reason) => reason == expected
            }
        }
        fn identity(value: int): int { value }
        fn uncheckedReturn(reason: string): Result<int, string> { Error(reason) }
        fn uncheckedRequest(message: Request): Request { message }
        async fn later(value: int): int { value }
        resource Reader(cleanup: int) {
            async read(divisor: int): int { 84 / await later(divisor) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        resource Validator(value: int, cleanup: int) {
            async check(divisor: int): Unit {
                let checked = value / await later(divisor)
                ()
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openValidator(value: int, divisor: int, cleanup: int): Validator { Validator(value / divisor, cleanup) }
        resource Writer(value: int, cleanup: int) {
            async put(expected: int): Unit {
                let checked = 1 / await later(if value == expected { 1 } else { 0 })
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

    private const string Read = "let value = using reader = Reader(message.readCleanup) { await reader.read(message.divisor) }";
    private const string Validate = "using validator = openValidator(value, message.validateOpen, message.validateCleanup) { await validator.check(message.validateInput) }";
    private const string Write = "using writer = openWriter(value, message.writeOpen, message.writeCleanup) { await writer.put(message.expected) }";
    private const string RefuseGuard = "if value < 0 { return Error(message.reason) } else { () }";
    private const string ZeroGuard = "if value != 0 { () } else { return Success(value) }";
    private const string Guards = RefuseGuard + "\n" + ZeroGuard;
    private const string Work = Validate + "\n" + Write;
    private const string Direct = "await Invoke<Worker>(message)";
    private const string Relay = "await relay(2, message)";

    private static string Handler(string name, string guards = Guards, string work = Work, string read = Read,
        string result = Direct) => $$"""

        actor {{name}} { Handle(message: Request): Result<int, string> {
            {{read}}
            {{guards}}
            {{work}}
            {{result}}
        } }
        """;

    [Fact]
    public async Task DirectHandleCanReturnAfterReaderReleaseBeforeSharedValidationAndWriting()
    {
        const string path = "direct-return-guard.ds";
        var compiled = DSharpCompiler.Compile(Module + Handler("DirectCaller") + Handler("RelayCaller", result: Relay), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected checked return guards: {string.Join("; ", compiled.Diagnostics)}");
        var callers = new[] { "DirectCaller", "RelayCaller" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        string[] rejected =
        [
            Handler("Bad", guards: Guards.Replace("value < 0", "identity(value) < 0", StringComparison.Ordinal)),
            Handler("Bad", guards: Guards.Replace("Error(message.reason)", "uncheckedReturn(message.reason)", StringComparison.Ordinal)),
            Handler("Bad", guards: Guards.Replace("else { () }", "else { let extra = value\n () }", StringComparison.Ordinal)),
            Handler("Bad", read: "let value = message.expected"),
            Handler("Bad", work: "()"),
            Handler("Bad", work: Work.Replace("await writer.put(message.expected)",
                "let ignored = await Invoke<Worker>(message)\n await writer.put(message.expected)", StringComparison.Ordinal)),
            Handler("Bad", result: "await Invoke<Worker>(uncheckedRequest(message))"),
            Handler("Bad", result: "await relay(2, message with { expected = value })")
        ];
        foreach (var code in rejected)
        {
            var result = DSharpCompiler.Compile(Module + code, path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(diagnostic => diagnostic.Code == "DS2047" && diagnostic.Path == path),
                $"Expected located DS2047 for unchecked direct guard or Invoke: {string.Join("; ", result.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-direct-return-guard-");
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
            Assert.Contains("Direct return guard passed", output);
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
            throw new TimeoutException("Generated relay return guard host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated relay return guard host failed: {output}");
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
            static object Request(int divisor = 2, int readCleanup = 0, int validateOpen = 1,
                int validateInput = 1, int validateCleanup = 0, int writeOpen = 1,
                int writeCleanup = 0, int expected = 42, string reason = "read declined") =>
                Call("request", divisor, readCleanup, validateOpen, validateInput, validateCleanup,
                    writeOpen, writeCleanup, expected, reason);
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
                    var refused = await Finish(handle, Request(divisor: -2, validateOpen: 0, writeOpen: 0, reason: "stored condition"));
                    Require((bool)Call("isDeclined", refused, "stored condition"), "early return must preserve the typed refusal");
                    var completed = await Finish(handle, Request(divisor: 85, validateOpen: 0, writeOpen: 0));
                    Require((bool)Call("isReadValue", completed, 0), "second guard must carry the zero read value");

                    await Accept(handle, Request());
                    await Accept(handle, Request(divisor: 3, expected: 28));

                    await Reject<DivideByZeroException>(handle, Request(divisor: 0));
                    await Reject<OverflowException>(handle, Request(divisor: -2, readCleanup: 1, validateOpen: 0));
                    await Reject<OverflowException>(handle, Request(divisor: 85, readCleanup: 1, validateOpen: 0));
                    await Reject<DivideByZeroException>(handle, Request(validateOpen: 0, validateCleanup: 1, writeOpen: 0));
                    await Reject<OverflowException>(handle, Request(validateInput: 0, validateCleanup: 1, writeOpen: 0));
                    await Reject<OverflowException>(handle, Request(validateCleanup: 1, writeOpen: 0));
                    await Reject<DivideByZeroException>(handle, Request(writeOpen: 0, writeCleanup: 1));
                    await Reject<OverflowException>(handle, Request(writeCleanup: 1, expected: 40));
                }
                Console.WriteLine("Direct return guard passed");
            }

            static async Task<object> Finish(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0, "early return must skip Invoke");
                return Result(pending);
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
