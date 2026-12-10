using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class MatchedOwnedReadTests
{
    private const string Declarations = """
        module Demo
        type Selector { selected: int
            left: int
            fallback: int
            cleanup: int }
        type Work { value: int }
        fn choose(): bool { true }
        fn identity(value: int): int { value }
        async fn completed(value: int): int { value }
        resource Reader(releaseOffset: int) {
            async read(divisor: int): int { await completed(72 / divisor) }
            async release(): Unit {
                let ignored = await completed(2147483647 + releaseOffset)
                ()
            }
        }
        actor Worker { Handle(message: Work): int { message.value } }
        """;

    private const string Selection = """
        match message.selected {
            1 => await reader.read(message.left)
            value when value > 1 => await reader.read(value)
            _ => await reader.read(message.fallback)
        }
        """;

    [Fact]
    public async Task MatchSelectsAnOwnedReadBeforeActorInvoke()
    {
        (string Original, string Invalid, string Diagnostic)[] rejected =
        [
            ("match message.selected", "match identity(message.selected)", "DS2047"),
            ("when value > 1", "when choose()", "DS2047"),
            ("await reader.read(value)", "await reader.read(identity(value))", "DS2047"),
            ("await reader.read(message.left)", "await completed(message.left)", "DS2047"),
            ("await reader.read(message.left)", "reader.read(message.left)", "DS2041"),
            ("await reader.read(message.left)", "await Invoke<Worker>(Work { value = message.left })", "DS2047"),
            ("await reader.read(message.left)", "using other = Reader(0) { await other.read(message.left) }", "DS2047")
        ];
        foreach (var (original, invalid, diagnostic) in rejected)
        {
            var expression = Selection.Replace(original, invalid, StringComparison.Ordinal);
            var failure = DSharpCompiler.Compile(Source(expression), "invalid-matched-owned-read.ds");
            Assert.Null(failure.CSharp);
            Assert.True(failure.Diagnostics.Any(item => item.Code == diagnostic &&
                item.Path == "invalid-matched-owned-read.ds"),
                $"Expected {diagnostic} for {invalid}: {string.Join("; ", failure.Diagnostics)}");
        }

        var compiled = DSharpCompiler.Compile(Source(Selection), "matched-owned-read.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-matched-owned-").FullName;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal));
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.csproj"), $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup>
                  <ItemGroup><Reference Include="DSharp.Runtime"><HintPath>{SecurityElement.Escape(runtime)}</HintPath></Reference></ItemGroup>
                </Project>
                """);
            await File.WriteAllTextAsync(Path.Combine(directory, "global.json"), """{"sdk":{"version":"11.0.100","rollForward":"disable"}}""");
            await File.WriteAllTextAsync(Path.Combine(directory, "NuGet.Config"), """<configuration><packageSources><clear/></packageSources></configuration>""");
            await Run(directory, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            await Run(directory, Path.Combine(directory, "bin/Release/net11.0/Generated.dll"));
        }
        finally { Directory.Delete(directory, true); }
    }

    private static string Source(string expression) => $$"""
        {{Declarations}}
        actor Caller {
            Handle(message: Selector): int {
                let value =
                    using reader = Reader(message.cleanup) {
                        {{expression}}
                    }
                await Invoke<Worker>(Work { value = value })
            }
        }
        """;

    private static async Task Run(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Matched owned-read host timed out."); }
        Assert.True(process.ExitCode == 0, await stdout + await stderr);
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            private static async Task Main()
            {
                var caller = typeof(Program).Assembly.GetTypes()
                    .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
                    .Single(method => method.Name == "CALLER_METHOD");
                var inputType = caller.GetParameters()[1].ParameterType;
                Task<int> Start(RecordingDispatcher dispatcher, int selected, int left, int fallback, int cleanup) =>
                    (Task<int>)caller.Invoke(null, [dispatcher, Activator.CreateInstance(inputType, selected, left, fallback, cleanup)!])!;

                foreach (var (selected, left, fallback, expected) in new[] { (1, 2, 0, 36), (3, 0, 0, 24), (0, 0, 6, 12) })
                {
                    var dispatcher = new RecordingDispatcher();
                    Require(await Start(dispatcher, selected, left, fallback, 0) == expected);
                    Require(dispatcher.Messages.SequenceEqual([expected]));
                }

                await Reject(typeof(DivideByZeroException), 0, 0);
                await Reject(typeof(OverflowException), 3, 1);
                await Reject(typeof(OverflowException), 0, 1);

                async Task Reject(Type expected, int selected, int cleanup)
                {
                    var dispatcher = new RecordingDispatcher();
                    try { await Start(dispatcher, selected, 0, 0, cleanup); }
                    catch (Exception failure)
                    {
                        Require(failure.GetType() == expected && dispatcher.Messages.Count == 0);
                        return;
                    }
                    throw new InvalidOperationException($"Expected {expected.Name} before dispatcher admission.");
                }
            }

            private static void Require(bool condition)
            {
                if (!condition) throw new InvalidOperationException("Unexpected match outcome or dispatcher call.");
            }
        }

        sealed class RecordingDispatcher : IActorDispatcher
        {
            internal List<int> Messages { get; } = [];

            public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                var value = (int)message!.GetType().GetProperty("value")!.GetValue(message)!;
                Messages.Add(value);
                return Task.FromResult((TResult)(object)value);
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) =>
                throw new InvalidOperationException("Unexpected targeted Dispatch.");

            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) =>
                throw new InvalidOperationException("Unexpected publication.");
        }
        """;
}
