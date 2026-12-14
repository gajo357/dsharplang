using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class PerItemResourceHandoffTests
{
    private const string Module = """
        module Demo
        type Entry { readOpen: int
            readInput: int
            readClose: int
            writeOpen: int
            expected: int
            writeClose: int }
        type Request { entries: List<Entry>
            value: int }
        fn entry(readOpen: int, readInput: int, readClose: int, writeOpen: int, expected: int, writeClose: int): Entry {
            Entry { readOpen = readOpen
                readInput = readInput
                readClose = readClose
                writeOpen = writeOpen
                expected = expected
                writeClose = writeClose }
        }
        fn emptyRequest(): Request { Request { entries = []
            value = 7 } }
        fn pairRequest(first: Entry, second: Entry): Request { Request { entries = [first, second]
            value = 7 } }
        async fn later(value: int): int { value }
        fn identity(value: int): int { value }
        resource Reader(seed: int, cleanup: int) {
            async read(input: int): int { seed / await later(input) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openReader(divisor: int, cleanup: int): Reader { Reader(84 / divisor, cleanup) }
        resource Writer(seed: int, cleanup: int) {
            async write(value: int, expected: int): Unit {
                let matched = if seed == expected { if value == expected { 1 } else { 0 } } else { 0 }
                let checked = 84 / await later(matched)
                ()
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openWriter(value: int, divisor: int, cleanup: int): Writer { Writer(value / divisor, cleanup) }
        actor Worker { Handle(message: Request): int { message.value } }
        """;

    private const string Handoff = """
        let value = using reader = openReader(item.readOpen, item.readClose) { await reader.read(item.readInput) }
        """;

    private const string Write = """
        using writer = openWriter(value, item.writeOpen, item.writeClose) {
            await writer.write(value, item.expected)
        }
        """;

    private static string Source(string prelude = Handoff, string write = Write, string result = "await Invoke<Worker>(message)") =>
        Module + "\n" + $$"""
        actor Caller { Handle(message: Request): int {
            for item in message.entries {
                {{prelude}}
                {{write}}
            }
            {{result}}
        } }
        """;

    [Fact]
    public async Task ImmutableReadResultFeedsSeparateOwnedWriteBeforeInvoke()
    {
        const string path = "per-item-resource-handoff.ds";
        var control = DSharpCompiler.Compile(Source(prelude: "", write: Write.Replace("value", "item.expected", StringComparison.Ordinal)), path);
        Assert.True(control.CSharp is not null && control.Diagnostics.Count == 0 && control.RequiresRuntime,
            $"Expected one-scope control acceptance: {string.Join("; ", control.Diagnostics)}");
        var compiled = DSharpCompiler.Compile(Source(), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected handoff acceptance: {string.Join("; ", compiled.Diagnostics)}");
        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");
        Assert.True(caller.RequiresDispatcher);

        (string Program, string Code)[] rejectedSources =
        [
            (Source(prelude: "let value = identity(item.readInput)"), "DS2047"),
            (Source(prelude: Handoff.Replace("await reader.read(item.readInput)", "reader", StringComparison.Ordinal)), "DS2041"),
            (Source(prelude: Handoff.Replace("await reader.read", "reader.read", StringComparison.Ordinal)), "DS2041"),
            (Source(prelude: Handoff + "\nlet extra = identity(value)"), "DS2047"),
            (Source(write: Write.Replace("openWriter(value,", "openWriter(identity(value),", StringComparison.Ordinal)), "DS2047"),
            (Source(write: Write.Replace("await writer.write", "let ignored = await Invoke<Worker>(message)\n await writer.write", StringComparison.Ordinal)), "DS2047"),
            (Source(result: "await Invoke<Worker>(Request { entries = []\n value = value })"), "DS2007")
        ];
        foreach (var (program, code) in rejectedSources)
        {
            var rejected = DSharpCompiler.Compile(program, path);
            Assert.Null(rejected.CSharp);
            Assert.True(rejected.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code} in resource handoff: {string.Join("; ", rejected.Diagnostics)}");
        }

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-per-item-resource-handoff-");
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
            Assert.Contains("separate per-item scopes passed", output);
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
            throw new TimeoutException("Generated resource handoff host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated resource handoff host failed: {output}");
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
            static readonly MethodInfo Handle = Find("CALLER_METHOD");

            static object Entry(int readOpen = 1, int readInput = 2, int readClose = 0,
                int writeOpen = 1, int expected = 42, int writeClose = 0) =>
                Find("entry").Invoke(null, [readOpen, readInput, readClose, writeOpen, expected, writeClose])!;
            static object Pair(object first, object second) => Find("pairRequest").Invoke(null, [first, second])!;
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static async Task Main()
            {
                var second = Entry(readOpen: 2, readInput: 3, expected: 14);
                foreach (var request in new[] { Find("emptyRequest").Invoke(null, [])!, Pair(Entry(), second) })
                {
                    var dispatcher = new Dispatcher(request);
                    var pending = (Task<int>)Handle.Invoke(null, [dispatcher, request])!;
                    await dispatcher.Entered.Task.WaitAsync(Timeout);
                    Require(dispatcher.Calls == 1 && !pending.IsCompleted, "Handle must await one Invoke");
                    dispatcher.Result.SetResult(42);
                    Require(await pending.WaitAsync(Timeout) == 42, "Handle did not return the Invoke result");
                }

                await Reject<DivideByZeroException>("read acquisition", Pair(Entry(readOpen: 0, readClose: 1), second));
                await Reject<DivideByZeroException>("read operation", Pair(Entry(readInput: 0, writeClose: 1), second));
                await Reject<OverflowException>("read release supersedes read operation",
                    Pair(Entry(readInput: 0, readClose: 1), second));
                await Reject<OverflowException>("read release before writer acquisition",
                    Pair(Entry(readClose: 1, writeOpen: 0), second));
                await Reject<DivideByZeroException>("write acquisition", Pair(Entry(writeOpen: 0, writeClose: 1), second));
                await Reject<DivideByZeroException>("second item uses its own value", Pair(Entry(), Entry(readInput: 6)));
                await Reject<OverflowException>("write release supersedes write operation",
                    Pair(Entry(expected: 9, writeClose: 1), second));
                await Reject<OverflowException>("write release before next reader acquisition",
                    Pair(Entry(writeClose: 1), Entry(readOpen: 0)));
                Console.WriteLine("separate per-item scopes passed");
            }

            static async Task Reject<T>(string step, object request) where T : Exception
            {
                var dispatcher = new Dispatcher(request);
                try
                {
                    await ((Task<int>)Handle.Invoke(null, [dispatcher, request])!).WaitAsync(Timeout);
                    throw new Exception($"Expected {typeof(T).Name} during {step}");
                }
                catch (T) { }
                Require(dispatcher.Calls == 0, $"{step} must prevent Invoke");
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
