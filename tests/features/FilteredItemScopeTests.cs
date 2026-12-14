using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class FilteredItemScopeTests
{
    private const string Module = """
        module Demo
        type Work { | Run(int)
            | Skip }
        type Entry { enabled: bool
            work: Work
            divisor: int
            input: int
            cleanup: int }
        type Request { entries: List<Entry>
            value: int }
        fn entry(enabled: bool, divisor: int, input: int, cleanup: int): Entry {
            let work = if enabled { Work.Run(divisor) } else { Work.Skip }
            Entry { enabled = enabled
                work = work
                divisor = divisor
                input = input
                cleanup = cleanup }
        }
        fn emptyRequest(): Request { Request { entries = []
            value = 7 } }
        fn pairRequest(first: Entry, second: Entry): Request { Request { entries = [first, second]
            value = 7 } }
        async fn later(value: int): int { value }
        fn select(value: bool): bool { value }
        fn eligible(value: int): bool { value >= 0 }
        fn unrelated(): Unit { () }
        resource Writer(seed: int, cleanup: int) {
            async write(input: int): Unit {
                let checked = seed / await later(input)
                ()
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn open(divisor: int, cleanup: int): Writer { Writer(84 / divisor, cleanup) }
        actor Worker { Handle(message: Request): int { message.value } }
        async fn relay(message: Request): int { await Invoke<Worker>(message) }
        """;

    private const string Conditional = """
        if item.enabled {
            using writer = open(item.divisor, item.cleanup) { await writer.write(item.input) }
        } else { () }
        """;

    private const string Matched = """
        match item.work {
            Work.Run(divisor) when divisor >= 0 => using writer = open(divisor, item.cleanup) { await writer.write(item.input) }
            Work.Run(_) => ()
            Work.Skip => ()
        }
        """;

    private static string Handler(string name, string selection, string result = "await Invoke<Worker>(message)") => $$"""

        actor {{name}} { Handle(message: Request): int {
            for item in message.entries {
                {{selection}}
            }
            {{result}}
        } }
        """;

    [Fact]
    public async Task SelectsAndReleasesOwnedWorkIndependentlyForEachItem()
    {
        const string path = "filtered-item-scopes.ds";
        const string operation = "await writer.write(item.input)";
        (string Handler, string Code)[] invalid =
        [
            (Handler("Caller", Conditional.Replace("item.enabled", "select(item.enabled)", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", Matched.Replace("when divisor >= 0", "when eligible(divisor)", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", Matched.Replace("Work.Skip => ()", "", StringComparison.Ordinal)), "DS2020"),
            (Handler("Caller", "if item.enabled { () } else { () }"), "DS2047"),
            (Handler("Caller", Conditional.Replace("else { () }", "else { unrelated() }", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", Conditional.Replace(operation, "writer.write(item.input)", StringComparison.Ordinal)), "DS2041"),
            (Handler("Caller", Conditional.Replace(operation, "let ignored = await Invoke<Worker>(message)\n ()", StringComparison.Ordinal)), "DS2047"),
            (Handler("Caller", Matched, "await Invoke<Worker>(Request { entries = []\n value = divisor })"), "DS2007")
        ];
        foreach (var (handler, code) in invalid)
        {
            var rejected = DSharpCompiler.Compile(Module + handler, path);
            Assert.Null(rejected.CSharp);
            Assert.Contains(rejected.Diagnostics, diagnostic => diagnostic.Code == code && diagnostic.Path == path);
        }

        var compiled = DSharpCompiler.Compile(Module + Handler("ConditionalCaller", Conditional) +
            Handler("MatchedCaller", Matched, "await relay(message)"), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        var conditional = Assert.Single(compiled.Actors, actor => actor.Name == "ConditionalCaller");
        var matched = Assert.Single(compiled.Actors, actor => actor.Name == "MatchedCaller");
        Assert.True(conditional.RequiresDispatcher);
        Assert.True(matched.RequiresDispatcher);

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-filtered-item-scope-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"), Host
                .Replace("CONDITIONAL_METHOD", conditional.ImplementationName, StringComparison.Ordinal)
                .Replace("MATCHED_METHOD", matched.ImplementationName, StringComparison.Ordinal));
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
            Assert.Contains("filtered item scopes passed", output);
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
            throw new TimeoutException("Generated filtered item scope host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated filtered item scope host failed: {output}");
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
            static object Entry(bool enabled = true, int divisor = 1, int input = 2, int cleanup = 0) =>
                Find("entry").Invoke(null, [enabled, divisor, input, cleanup])!;
            static object Pair(object first, object second) => Find("pairRequest").Invoke(null, [first, second])!;
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static async Task Main()
            {
                var conditional = Find("CONDITIONAL_METHOD");
                var matched = Find("MATCHED_METHOD");
                var skipped = Entry(enabled: false, divisor: 0, input: 0, cleanup: 1);
                var active = Entry();
                foreach (var handle in new[] { conditional, matched })
                {
                    await Accept(handle, Find("emptyRequest").Invoke(null, [])!);
                    await Accept(handle, Pair(skipped, skipped));
                    await Accept(handle, Pair(skipped, active));
                    await Accept(handle, Pair(active, skipped));

                    await Reject<DivideByZeroException>(handle, Pair(Entry(divisor: 0, cleanup: 1), active));
                    await Reject<DivideByZeroException>(handle, Pair(skipped, Entry(input: 0)));
                    await Reject<OverflowException>(handle, Pair(Entry(input: 0, cleanup: 1), Entry(divisor: 0)));
                    await Reject<OverflowException>(handle, Pair(Entry(cleanup: 1), Entry(divisor: 0)));
                    await Reject<OverflowException>(handle, Pair(active, Entry(cleanup: 1)));
                }
                var guardedOut = Entry(divisor: -1, input: 0, cleanup: 1);
                await Accept(matched, Pair(guardedOut, active));
                Console.WriteLine("filtered item scopes passed");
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
                    throw new Exception("expected a selected scope fault");
                }
                catch (T) { }
                Require(dispatcher.Calls == 0, "a selected scope fault must prevent Invoke");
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
                if (route.Key != "Demo.Worker" || typeof(TResult) != typeof(int) || !ReferenceEquals(message, expected))
                    throw new Exception("Invoke must retain the original request and target");
                Entered.SetResult();
                return (Task<TResult>)(object)Result.Task;
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
