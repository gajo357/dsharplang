using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class NestedOwnedSelectionTests
{
    private const string Declarations = """
        module Demo
        type Selector { enabled: bool
            useBound: bool
            selected: int
            alternate: int
            fallback: int
            outside: int
            cleanup: int }
        type Work { value: int }
        fn choose(): bool { true }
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
        if message.enabled {
            match message.selected {
                value when value > 1 => if message.useBound {
                    await reader.read(value)
                } else {
                    await reader.read(message.alternate)
                }
                _ => await reader.read(message.fallback)
            }
        } else {
            await reader.read(message.outside)
        }
        """;

    [Fact]
    public async Task NestedSelectionsCompleteOneReadBeforeActorInvoke()
    {
        (string Original, string Invalid, string Code)[] rejected =
        [
            ("if message.useBound", "if choose()", "DS2047"),
            ("await reader.read(value)", "await completed(value)", "DS2047"),
            ("await reader.read(value)", "let divisor = value\nawait reader.read(divisor)", "DS2047"),
            ("await reader.read(message.alternate)", "using other = Reader(0) { await other.read(message.alternate) }", "DS2047"),
            ("await reader.read(message.fallback)", "await Invoke<Worker>(Work { value = message.fallback })", "DS2047"),
            ("_ => await reader.read(message.fallback)", "", "DS2020")
        ];
        foreach (var (original, invalid, code) in rejected)
        {
            var source = Source(Selection.Replace(original, invalid, StringComparison.Ordinal));
            var failure = DSharpCompiler.Compile(source, "invalid-nested-owned-selection.ds");
            Assert.Null(failure.CSharp);
            Assert.Contains(failure.Diagnostics, item => item.Code == code && item.Path == "invalid-nested-owned-selection.ds");
        }

        var compiled = DSharpCompiler.Compile(Source(Selection), "nested-owned-selection.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-nested-owned-").FullName;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"),
                Host.Replace("CALLER_METHOD", caller.ImplementationName, StringComparison.Ordinal));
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

    private static string Source(string selection) => $$"""
        {{Declarations}}
        actor Caller {
            Handle(message: Selector): int {
                let value =
                    using reader = Reader(message.cleanup) {
                        {{selection}}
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
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Nested owned-selection host timed out."); }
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
                Task<int> Start(RecordingDispatcher dispatcher, bool enabled, bool useBound, int selected,
                    int alternate, int fallback, int outside, int cleanup) =>
                    (Task<int>)caller.Invoke(null, [dispatcher,
                        Activator.CreateInstance(inputType, enabled, useBound, selected, alternate, fallback, outside, cleanup)!])!;

                var cases = new[] { (true, true, 3, 0, 0, 0, 24), (true, false, 3, 4, 0, 0, 18),
                    (true, true, 0, 0, 6, 0, 12), (false, false, 3, 0, 0, 8, 9) };
                foreach (var (enabled, useBound, selected, alternate, fallback, outside, expected) in cases)
                {
                    var dispatcher = new RecordingDispatcher();
                    Require(await Start(dispatcher, enabled, useBound, selected, alternate, fallback, outside, 0) == expected);
                    Require(dispatcher.Messages.SequenceEqual([expected]));
                }

                await Reject(typeof(DivideByZeroException), 0, 0);
                await Reject(typeof(OverflowException), 4, 1);
                await Reject(typeof(OverflowException), 0, 1);

                async Task Reject(Type expected, int alternate, int cleanup)
                {
                    var dispatcher = new RecordingDispatcher();
                    try { await Start(dispatcher, true, false, 3, alternate, 0, 0, cleanup); }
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
                if (!condition) throw new InvalidOperationException("Unexpected selection outcome or dispatcher call.");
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
