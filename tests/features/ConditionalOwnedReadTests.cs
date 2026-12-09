using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ConditionalOwnedReadTests
{
    private const string Declarations = """
        module Demo
        type Selector { first: bool
            left: int
            right: int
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

    [Fact]
    public async Task ConditionalOwnedReadCompletesBeforeActorInvoke()
    {
        (string Expression, string Code)[] rejected =
        [
            ("if choose() { await reader.read(message.left) } else { await reader.read(message.right) }", "DS2047"),
            ("if message.first { await completed(message.left) } else { await reader.read(message.right) }", "DS2047"),
            ("if message.first { let local = message.left\n await reader.read(local) } else { await reader.read(message.right) }", "DS2047"),
            ("if message.first { let alias = reader\n await alias.read(message.left) } else { await reader.read(message.right) }", "DS2041"),
            ("if message.first { await Invoke<Worker>(Work { value = message.left }) } else { await reader.read(message.right) }", "DS2047")
        ];
        foreach (var (expression, code) in rejected)
        {
            var checkedSource = DSharpCompiler.Compile(Source(expression), "invalid-conditional-owned-read.ds");
            Assert.Null(checkedSource.CSharp);
            Assert.True(checkedSource.Diagnostics.Any(diagnostic => diagnostic.Code == code &&
                diagnostic.Path == "invalid-conditional-owned-read.ds"),
                $"Expected {code} for {expression}: {string.Join("; ", checkedSource.Diagnostics)}");
        }

        const string selection = "if message.first { await reader.read(message.left) } else { await reader.read(message.right) }";
        var compiled = DSharpCompiler.Compile(Source(selection), "conditional-owned-read.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-conditional-owned-").FullName;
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
                    using reader = Reader(message.cleanup) { {{expression}} }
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
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Conditional owned-read host timed out."); }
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
                Task<int> Start(RecordingDispatcher dispatcher, bool first, int left, int right, int cleanup) =>
                    (Task<int>)caller.Invoke(null, [dispatcher, Activator.CreateInstance(inputType, first, left, right, cleanup)!])!;

                var left = new RecordingDispatcher();
                var right = new RecordingDispatcher();
                Require(await Start(left, true, 2, 0, 0) == 36 && left.Messages.SequenceEqual([36]));
                Require(await Start(right, false, 0, 3, 0) == 24 && right.Messages.SequenceEqual([24]));

                await Reject(typeof(DivideByZeroException), true, 0, 3, 0);
                await Reject(typeof(OverflowException), false, 0, 3, 1);
                await Reject(typeof(OverflowException), true, 0, 3, 1);

                async Task Reject(Type expected, bool first, int leftValue, int rightValue, int cleanup)
                {
                    var dispatcher = new RecordingDispatcher();
                    try { await Start(dispatcher, first, leftValue, rightValue, cleanup); }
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
                if (!condition) throw new InvalidOperationException("Unexpected conditional resource outcome or dispatcher call.");
            }
        }

        sealed class RecordingDispatcher : IActorDispatcher
        {
            internal List<int> Messages { get; } = [];

            public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                var data = (int)message!.GetType().GetProperty("value")!.GetValue(message)!;
                Messages.Add(data);
                return Task.FromResult((TResult)(object)data);
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) =>
                throw new InvalidOperationException("Unexpected targeted Dispatch.");

            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) =>
                throw new InvalidOperationException("Unexpected publication.");
        }
        """;
}
