using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ActorHelperSecondReaderDataTests
{
    private const string Module = """
        module Demo
        type Request { firstItem: int
            firstOpen: int
            firstCleanup: int
            firstWriterCleanup: int
            secondOpen: int
            firstRoute: int
            secondItem: int
            secondCleanup: int
            writerCleanup: int
            stamp: int }
        fn request(firstItem: int, firstOpen: int, firstCleanup: int, firstWriterCleanup: int, secondOpen: int,
            firstRoute: int, secondItem: int, secondCleanup: int, writerCleanup: int, stamp: int): Request {
            Request { firstItem = firstItem
                firstOpen = firstOpen
                firstCleanup = firstCleanup
                firstWriterCleanup = firstWriterCleanup
                secondOpen = secondOpen
                firstRoute = firstRoute
                secondItem = secondItem
                secondCleanup = secondCleanup
                writerCleanup = writerCleanup
                stamp = stamp }
        }
        fn identity(value: int): int { value }
        async fn later(value: int): int { value }
        resource Reader(seed: int, cleanup: int) {
            async first(item: int): List<int> { [await later(item)] }
            async firstPage(item: int, route: int): (List<int>, int) { ([await later(item)], seed / await later(route)) }
            async second(divisor: int, item: int, stamp: int): (List<int>, int) {
                ([seed / await later(divisor), item], stamp)
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openReader(divisor: int, cleanup: int): Reader { Reader(84 / divisor, cleanup) }
        resource Writer(seed: int, cleanup: int) {
            async write(item: int): Unit {
                let checked = seed / await later(item)
                ()
            }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        fn openWriter(item: int, cleanup: int): Writer { Writer(84 / item, cleanup) }
        actor Worker { Handle(message: Request): int { message.firstItem } }
        """;

    private const string First = """
        let (firstItems, route) = using reader = openReader(message.firstOpen, message.firstCleanup) { await reader.firstPage(message.firstItem, message.firstRoute) }
        for item in firstItems { using writer = openWriter(item, message.firstWriterCleanup) { await writer.write(item) } }
        """;
    private const string FirstWithoutRoute = """
        let firstItems = using reader = openReader(message.firstOpen, message.firstCleanup) { await reader.first(message.firstItem) }
        for item in firstItems { using writer = openWriter(item, message.firstWriterCleanup) { await writer.write(item) } }
        """;
    private const string Second = """
        let (secondItems, stamp) = using reader = openReader(message.secondOpen, message.secondCleanup) { await reader.second(2, message.secondItem, message.stamp) }
        if stamp < 0 { return stamp } else { () }
        for item in secondItems { using writer = openWriter(item, message.writerCleanup) { await writer.write(item) } }
        """;
    private const string Data = """
        let nextOpen = if route == 42 { message.secondOpen } else { 0 }
        let shouldStop = route == 84 && message.stamp == 101
        let shouldRead = route == 42
        """;
    private const string Guard = "if shouldStop { return message.stamp } else { () }";
    private const string BeforeSecond = Data + "\n" + Guard + "\n";
    private static readonly string Derived = Second.Replace("openReader(message.secondOpen",
        "openReader(nextOpen", StringComparison.Ordinal);
    private static readonly string Required = BeforeSecond + Derived;
    private static readonly string Selected = BeforeSecond + Select("shouldRead", Derived);
    private const string Cleanup = "if stamp == 99 { message.writerCleanup } else { 0 }";
    private const string WriterData = "let cleanup = " + Cleanup + "\n" + """
        let shouldReturn = (stamp == 101 || stamp < 0) && cleanup == 0
        if shouldReturn { return stamp } else { () }
        """;
    private static readonly string PostRelease = Second
        .Replace("if stamp < 0 { return stamp } else { () }", WriterData, StringComparison.Ordinal)
        .Replace("openWriter(item, message.writerCleanup)", "openWriter(item, cleanup)", StringComparison.Ordinal);
    private static readonly string RoutedPostRelease = PostRelease
        .Replace("openReader(message.secondOpen", "openReader(nextOpen", StringComparison.Ordinal);
    private static readonly string RequiredPostRelease = BeforeSecond + RoutedPostRelease;
    private static readonly string SelectedPostRelease = BeforeSecond + Select("shouldRead", RoutedPostRelease);
    private static readonly string OptionalFirst = Select("message.firstRoute == 2", FirstWithoutRoute);

    private static string Select(string condition, string batch) =>
        "if " + condition + " {\n" + batch + "\n} else { () }";

    private static string Helper(string name, string second, string invocation = "await Invoke<Worker>(message)", string first = First) => $$"""

        actor {{name}} {
            async finish(marker: int, message: Request): int {
                {{first}}
                {{second}}
                {{invocation}}
            }
            Handle(message: Request): int { await finish(2, message) }
        }
        """;

    [Fact]
    public async Task SecondReaderCanSupplyImmutableWriterInputsAfterRelease()
    {
        const string path = "actor-helper-second-reader-data.ds";
        var controls = DSharpCompiler.Compile(Module +
            Helper("RequiredControl", Required) + Helper("SelectedControl", Selected), path);
        Assert.True(controls.CSharp is not null && controls.Diagnostics.Count == 0,
            $"Expected required and selected second-stage controls: {string.Join("; ", controls.Diagnostics)}");

        var compiled = DSharpCompiler.Compile(Module +
            Helper("RequiredCaller", RequiredPostRelease) + Helper("SelectedCaller", SelectedPostRelease) +
            Helper("OptionalFirstCaller", PostRelease, first: OptionalFirst), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            $"Expected derived writer inputs from the released second reader: {string.Join("; ", compiled.Diagnostics)}");

        (string Helper, string Code)[] rejected =
        [
            (Helper("Bad", RequiredPostRelease.Replace(Cleanup, "identity(message.writerCleanup)", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", RequiredPostRelease.Replace(Cleanup, "await later(message.writerCleanup)", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", SelectedPostRelease.Replace(Cleanup, "await Invoke<Worker>(message)", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", RequiredPostRelease.Replace("in secondItems", "in firstItems", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", SelectedPostRelease.Replace("in secondItems", "in [cleanup]", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", RequiredPostRelease.Replace("for item in secondItems", "let alias = secondItems\nfor item in alias", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", SelectedPostRelease, "await Invoke<Worker>(message with { stamp = cleanup })"), "DS2007"),
            (Helper("Bad", RequiredPostRelease, "await Invoke<Worker>(message with { stamp = cleanup })"), "DS2047"),
            (Helper("Bad", SelectedPostRelease.Replace("\n} else { () }",
                "\n} else { let extra = message.firstItem\n () }", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", RequiredPostRelease.Replace(
                "for item in secondItems { using writer = openWriter(item, cleanup) { await writer.write(item) } }", "", StringComparison.Ordinal)), "DS2047"),
            (Helper("Bad", SelectedPostRelease.Replace("await writer.write(item)",
                "let result = await Invoke<Worker>(message)\n await writer.write(item)", StringComparison.Ordinal)), "DS2047")
        ];
        foreach (var (source, code) in rejected)
        {
            var result = DSharpCompiler.Compile(Module + source, path);
            Assert.True(result.CSharp is null && result.Diagnostics.Any(diagnostic =>
                diagnostic.Code == code && diagnostic.Path == path),
                $"Expected located {code}: {source}{Environment.NewLine}{string.Join("; ", result.Diagnostics)}");
        }

        var callers = new[] { "RequiredCaller", "SelectedCaller", "OptionalFirstCaller" }.Select(name =>
            Assert.Single(compiled.Actors, actor => actor.Name == name)).ToArray();
        Assert.All(callers, actor => Assert.True(actor.RequiresDispatcher));

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-helper-second-reader-data-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            var handles = string.Join(", ", callers.Select(actor => $"\"{actor.ImplementationName}\""));
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"),
                Host.Replace("CALLER_METHODS", handles, StringComparison.Ordinal));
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
            Assert.Contains("second-reader data passed", output);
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
            throw new TimeoutException("Generated second-reader data host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated second-reader data host failed: {output}");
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
            static object Request(int firstItem = 3, int firstOpen = 1, int firstCleanup = 0, int firstWriterCleanup = 0,
                int secondOpen = 1, int firstRoute = 2, int secondItem = 5, int secondCleanup = 0,
                int writerCleanup = 0, int stamp = 1) =>
                Find("request").Invoke(null, [firstItem, firstOpen, firstCleanup, firstWriterCleanup, secondOpen,
                    firstRoute, secondItem, secondCleanup, writerCleanup, stamp])!;
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static async Task Main()
            {
                string[] callerNames = [CALLER_METHODS];
                foreach (var name in callerNames)
                {
                    var handle = Find(name);
                    await Accept(handle, Request(writerCleanup: 1));
                    await Accept(handle, name == callerNames[1]
                        ? Request(firstRoute: 1, secondOpen: 0, secondCleanup: 1)
                        : name == callerNames[2]
                            ? Request(firstRoute: 1, firstOpen: 0, firstCleanup: 1)
                            : Request(secondOpen: 2));
                    await Accept(handle, Request(stamp: 99));

                    if (name != callerNames[2])
                        await Return(handle, Request(firstRoute: 1, secondOpen: 0, stamp: 101), 101);
                    await Return(handle, Request(writerCleanup: 1, secondItem: 0, stamp: 101), 101);
                    await Return(handle, Request(writerCleanup: 1, secondItem: 0, stamp: -19), -19);

                    await Reject<DivideByZeroException>(handle, Request(firstOpen: 0, firstCleanup: 1, stamp: 101));
                    await Reject<OverflowException>(handle, Request(firstCleanup: 1, firstItem: 0, stamp: 101));
                    await Reject<OverflowException>(handle, Request(firstWriterCleanup: 1, stamp: 101));
                    await Reject<DivideByZeroException>(handle, Request(secondOpen: 0));
                    await Reject<OverflowException>(handle, Request(secondCleanup: 1, stamp: 101));
                    await Reject<DivideByZeroException>(handle, Request(secondItem: 0));
                    await Reject<OverflowException>(handle, Request(writerCleanup: 1, stamp: 99));
                }
                Console.WriteLine("second-reader data passed");
            }

            static async Task Return(MethodInfo handle, object request, int expected)
            {
                var dispatcher = new Dispatcher(request);
                var result = (Task<int>)handle.Invoke(null, [dispatcher, request])!;
                Require(await result.WaitAsync(Timeout) == expected && dispatcher.Calls == 0,
                    "the typed outcome must follow release and skip Invoke");
            }

            static async Task Accept(MethodInfo handle, object request)
            {
                var dispatcher = new Dispatcher(request);
                var pending = (Task<int>)handle.Invoke(null, [dispatcher, request])!;
                await dispatcher.Entered.Task.WaitAsync(Timeout);
                Require(dispatcher.Calls == 1 && !pending.IsCompleted, "Handle must await one Invoke");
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
