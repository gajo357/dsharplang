using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class BranchLocalOwnedReadTests
{
    private const string Selection = """
        if message.enabled {
            let first = await reader.read(message.first)
            match first {
                selected when selected > 0 => await reader.read(selected)
                _ => await reader.read(message.fallback)
            }
        } else {
            let first = await reader.read(message.alternate)
            await reader.read(first)
        }
        """;

    private static string Source(string selection) => $$"""
        module Demo
        type Request { enabled: bool
            first: int
            alternate: int
            fallback: int
            cleanup: int }
        type Work { value: int }
        async fn complete(value: int): int { value }
        resource Reader(cleanup: int) {
            async read(divisor: int): int {
                if divisor < 0 { await complete(2147483647 - divisor) }
                else { await complete(72 / divisor) }
            }
            async release(): Unit {
                let ignored = await complete(2147483647 + cleanup)
                ()
            }
        }
        actor Worker { Handle(message: Work): int { message.value } }
        actor Caller {
            Handle(message: Request): int {
                let value =
                    using reader = Reader(message.cleanup) {
                        {{selection}}
                    }
                await Invoke<Worker>(Work { value = value })
            }
        }
        """;

    [Fact]
    public async Task BranchLocalResultsDriveDependentOperationsBeforeInvoke()
    {
        const string initializer = "await reader.read(message.first)";
        (string Selection, string Code)[] rejected =
        [
            (Selection.Replace(initializer, "message.first", StringComparison.Ordinal), "DS2047"),
            (Selection.Replace(initializer, "await complete(message.first)", StringComparison.Ordinal), "DS2047"),
            (Selection.Replace(initializer,
                "using other = Reader(0) { await other.read(message.first) }", StringComparison.Ordinal), "DS2047"),
            (Selection.Replace(initializer, "reader.read(message.first)", StringComparison.Ordinal), "DS2041"),
            (Selection.Replace(initializer, "await Invoke<Worker>(Work { value = message.first })", StringComparison.Ordinal), "DS2047"),
            (Selection.Replace(initializer, "reader", StringComparison.Ordinal), "DS2041"),
            (Selection.Replace("let first = await reader.read(message.alternate)",
                "let sibling = await reader.read(message.alternate)", StringComparison.Ordinal), "DS2007")
        ];
        foreach (var (selection, code) in rejected)
        {
            const string path = "invalid-branch-local-owned-read.ds";
            var outcome = DSharpCompiler.Compile(Source(selection), path);
            Assert.Null(outcome.CSharp);
            Assert.True(outcome.Diagnostics.Any(item => item.Code == code && item.Path == path),
                $"Expected {code}: {string.Join("; ", outcome.Diagnostics)}");
        }

        var compiled = DSharpCompiler.Compile(Source(Selection), "branch-local-owned-read.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime missing: {runtime}");
        var directory = Directory.CreateTempSubdirectory("dsharp-branch-local-owned-").FullName;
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

    private static async Task Run(string directory, params string[] arguments)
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
            throw new TimeoutException("Branch-local owned-read host timed out.");
        }
        Assert.True(process.ExitCode == 0, await stdout + await stderr);
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        var caller = Assembly.GetExecutingAssembly().GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Single(method => method.Name == "CALLER_METHOD");
        var inputType = caller.GetParameters()[1].ParameterType;
        Task<int> Start(Dispatcher dispatcher, bool enabled, int first, int alternate, int fallback, int cleanup) =>
            (Task<int>)caller.Invoke(null, [dispatcher,
                Activator.CreateInstance(inputType, enabled, first, alternate, fallback, cleanup)!])!;

        await Verify(true, 3, 0, 0, 3);
        await Verify(true, 100, 0, 4, 18);
        await Verify(false, 0, 6, 0, 6);
        await Reject(typeof(DivideByZeroException), true, 0, 0, -1, 0);
        await Reject(typeof(DivideByZeroException), true, 100, 0, 0, 0);
        await Reject(typeof(DivideByZeroException), false, 0, 100, 0, 0);
        await Reject(typeof(OverflowException), true, 3, 0, 0, 1);
        await Reject(typeof(OverflowException), true, 100, 0, 0, 1);

        async Task Verify(bool enabled, int first, int alternate, int fallback, int expected)
        {
            var dispatcher = new Dispatcher();
            var answer = await Start(dispatcher, enabled, first, alternate, fallback, 0);
            if (answer != expected || !dispatcher.Values.SequenceEqual([expected]))
                throw new InvalidOperationException($"Expected one Invoke with {expected}, got {answer}.");
        }

        async Task Reject(Type expected, bool enabled, int first, int alternate, int fallback, int cleanup)
        {
            var dispatcher = new Dispatcher();
            try { await Start(dispatcher, enabled, first, alternate, fallback, cleanup); }
            catch (Exception fault) when (fault.GetType() == expected && dispatcher.Values.Count == 0) { return; }
            throw new InvalidOperationException($"Expected {expected.Name} before dispatcher admission.");
        }

        sealed class Dispatcher : IActorDispatcher
        {
            internal List<int> Values { get; } = [];
            public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                var value = (int)message!.GetType().GetProperty("value")!.GetValue(message)!;
                Values.Add(value);
                return Task.FromResult((TResult)(object)value);
            }
            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) =>
                throw new InvalidOperationException("Unexpected targeted Dispatch.");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) =>
                throw new InvalidOperationException("Unexpected publication.");
        }
        """;
}
