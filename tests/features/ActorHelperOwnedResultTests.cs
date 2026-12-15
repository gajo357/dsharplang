using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorHelperOwnedResultTests
{
    private const string Module = """
        module Demo
        type Request { divisor: int
            openDivisor: int
            cleanup: int
            reason: string }
        type Verified { value: int }
        fn request(divisor: int, openDivisor: int, cleanup: int, reason: string): Request {
            Request { divisor = divisor
                openDivisor = openDivisor
                cleanup = cleanup
                reason = reason }
        }
        fn reply(): Result<int, string> { Success(9) }
        fn isDeclined(result: Result<int, string>, expected: string): bool {
            match result { Success(_) => false
                Error(reason) => reason == expected }
        }
        fn isZero(result: Result<int, string>): bool {
            match result { Success(value) => value == 0
                Error(_) => false }
        }
        fn identity(value: int): int { value }
        fn uncheckedResult(reason: string): Result<int, string> { Error(reason) }
        async fn later(value: int): int { value }
        resource Reader(seed: int, cleanup: int) {
            async read(divisor: int, reason: string): Result<int, string> {
                let value = seed / await later(divisor)
                if value < 0 { Error(reason) } else { Success(value) }
            }
            async incompatible(): Result<int, bool> { Error(false) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openReader(divisor: int, marker: int, cleanup: int): Reader { Reader(84 / divisor / marker, cleanup) }
        actor Original { Handle(message: Request): Result<int, string> { Success(message.divisor) } }
        actor Validated { Handle(message: Verified): Result<int, string> { Success(message.value) } }
        """;

    private const string Read = "await reader.read(message.divisor, message.reason)";
    private const string Open = "using reader = openReader(message.openDivisor, marker, message.cleanup)";
    private const string Scope = Open + " { " + Read + " }";
    private const string After = "let value = (" + Scope + ")?";
    private const string Inside = "let value = " + Open + " { (" + Read + ")? }";
    private const string VerifiedInvoke = "await Invoke<Validated>(Verified { value = value })";
    private const string OriginalInvoke = "await Invoke<Original>(message)";
    private const string Guard = "if value == 0 { return Success(value) } else { () }";

    private static string Handler(string name, string binding = After, string invoke = VerifiedInvoke,
        string guard = "", string entry = "await finish(2, message)") => $$"""

        actor {{name}} {
            async finish(marker: int, message: Request): Result<int, string> {
                {{binding}}
                {{guard}}
                {{invoke}}
            }
            Handle(message: Request): Result<int, string> { {{entry}} }
        }
        """;

    [Fact]
    public async Task AwaitedHelperPropagatesTypedResultAfterOwnedReaderRelease()
    {
        const string path = "actor-helper-owned-result.ds";
        var control = DSharpCompiler.Compile(Module + Handler("InsideControl", Inside), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0 && control.RequiresRuntime,
            $"Expected inside-scope helper propagation: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(Module + Handler("ValidatedCaller") +
            Handler("OriginalCaller", invoke: OriginalInvoke, guard: Guard), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected checked propagation after helper scope: {string.Join("; ", compiled.Diagnostics)}");
        var callers = new[] { "ValidatedCaller", "OriginalCaller" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        (string Source, string Code)[] rejected =
        [
            (Handler("Bad", After.Replace(Read, "reader.read(message.divisor, message.reason)", StringComparison.Ordinal)), "DS2041"),
            (Handler("Bad", After.Replace(Read, "await reader.incompatible()", StringComparison.Ordinal)), "DS2025"),
            (Handler("Bad", After.Replace(Read, "let ignored = await Invoke<Original>(message)\n " + Read, StringComparison.Ordinal)), "DS2047"),
            (Handler("Bad", "let value = uncheckedResult(message.reason)?"), "DS2047"),
            (Handler("Bad", "let outcome = " + Scope + "\n let value = outcome?"), "DS2047"),
            (Handler("Bad", invoke: "await Invoke<Original>(message with { divisor = value })"), "DS2047"),
            (Handler("Bad", entry: "await finish(identity(2), message)"), "DS2047"),
            (Handler("Bad", entry: "await finish(2, message with { divisor = 2 })"), "DS2047")
        ];
        foreach (var (source, code) in rejected)
        {
            var result = DSharpCompiler.Compile(Module + source, path);
            Assert.Null(result.CSharp);
            Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == code && diagnostic.Path == path);
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime ABI missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-helper-owned-result-");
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
            Assert.Contains("Actor helper owned Results passed", output);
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
            throw new TimeoutException("Generated actor helper owned Result host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated actor helper owned Result host failed: {output}");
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
            static object Request(int divisor = 2, int openDivisor = 1, int cleanup = 0, string reason = "reader declined") =>
                Call("request", divisor, openDivisor, cleanup, reason);
            static Task Start(MethodInfo handle, object request, Dispatcher dispatcher) =>
                (Task)handle.Invoke(null, [dispatcher, request])!;
            static object Result(Task task) => task.GetType().GetProperty("Result")!.GetValue(task)!;
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static async Task Main()
            {
                string[] names = [CALLER_METHODS];
                var validated = Find(names[0]);
                var original = Find(names[1]);
                await Accept(validated, Request(), expectedValue: 21);
                await Accept(validated, Request(divisor: 3, openDivisor: 2), expectedValue: 7);
                await Accept(original, Request());
                await Accept(original, Request(divisor: 3));
                var guarded = await FinishWithoutInvoke(original, Request(divisor: 85));
                Require((bool)Call("isZero", guarded), "the existing guard must observe the released success");

                foreach (var name in names)
                {
                    var handle = Find(name);
                    var refusal = await FinishWithoutInvoke(handle, Request(divisor: -2, reason: "typed refusal"));
                    Require((bool)Call("isDeclined", refusal, "typed refusal"), "the reader's typed refusal must survive release");
                    await Reject<DivideByZeroException>(handle, Request(openDivisor: 0, cleanup: 1));
                    await Reject<DivideByZeroException>(handle, Request(divisor: 0));
                    await Reject<OverflowException>(handle, Request(divisor: 0, cleanup: 1));
                    await Reject<OverflowException>(handle, Request(divisor: -2, cleanup: 1));
                    await Reject<OverflowException>(handle, Request(cleanup: 1));
                }
                await Reject<OverflowException>(original, Request(divisor: 85, cleanup: 1));
                Console.WriteLine("Actor helper owned Results passed");
            }

            static async Task Accept(MethodInfo handle, object request, int? expectedValue = null)
            {
                var dispatcher = new Dispatcher(request, expectedValue);
                var pending = Start(handle, request, dispatcher);
                await dispatcher.Entered.Task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 1 && !pending.IsCompleted, "helper must await one Invoke");
                var reply = Call("reply");
                dispatcher.Reply.SetResult(reply);
                await pending.WaitAsync(Timeout);
                Require(ReferenceEquals(Result(pending), reply), "helper must forward the exact reply");
            }

            static async Task<object> FinishWithoutInvoke(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var pending = Start(handle, request, dispatcher);
                await pending.WaitAsync(Timeout);
                Require(dispatcher.Calls == 0, "early outcome must skip Invoke");
                return Result(pending);
            }

            static async Task Reject<T>(MethodInfo handle, object request) where T : Exception
            {
                var dispatcher = new Dispatcher(request);
                try { await Start(handle, request, dispatcher).WaitAsync(Timeout); throw new Exception("expected a resource fault"); }
                catch (T) { }
                Require(dispatcher.Calls == 0, "resource fault must prevent Invoke");
            }
        }

        sealed class Dispatcher(object request, int? expectedValue = null) : IActorDispatcher
        {
            public int Calls;
            public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource<object> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public async Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                Calls++;
                if (expectedValue is int value)
                {
                    if (route.Key != "Demo.Validated" || !Equals(message?.GetType().GetProperty("value")?.GetValue(message), value))
                        throw new Exception("Invoke must send the successful read value in the different target contract");
                }
                else if (route.Key != "Demo.Original" || !ReferenceEquals(request, message))
                {
                    throw new Exception("same-type Invoke must forward the exact original request");
                }
                Entered.SetResult();
                return (TResult)await Reply.Task;
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
