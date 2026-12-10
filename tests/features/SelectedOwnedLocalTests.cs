using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class SelectedOwnedLocalTests
{
    private const string Selection = """
        if message.useMatch {
            match message.primary {
                value when value > 0 => await reader.read(value)
                _ => await reader.read(message.fallback)
            }
        } else {
            await reader.read(message.alternate)
        }
        """;

    private static string Source(string selection) => $$"""
        module Demo
        type Request { useMatch: bool
            primary: int
            fallback: int
            alternate: int
            cleanup: int }
        type Work { value: int }
        fn choose(): bool { true }
        async fn complete(value: int): int { value }
        resource Reader(cleanup: int) {
            async read(divisor: int): int { await complete(72 / divisor) }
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
                        let first =
                            {{selection}}
                        let second = await reader.read(first)
                        second
                    }
                await Invoke<Worker>(Work { value = value })
            }
        }
        """;

    [Fact]
    public async Task SelectedOwnedLocalFeedsTheNextReadBeforeInvoke()
    {
        (string Selection, string Code)[] rejected =
        [
            (Selection.Replace("message.useMatch", "choose()", StringComparison.Ordinal), "DS2047"),
            (Selection.Replace("await reader.read(value)", "await complete(value)", StringComparison.Ordinal), "DS2047"),
            (Selection.Replace("await reader.read(message.alternate)",
                "using other = Reader(0) { await other.read(message.alternate) }", StringComparison.Ordinal), "DS2047"),
            (Selection.Replace("await reader.read(message.fallback)",
                "await Invoke<Worker>(Work { value = message.fallback })", StringComparison.Ordinal), "DS2047"),
            (Selection.Replace("await reader.read", "reader.read", StringComparison.Ordinal), "DS2041")
        ];
        foreach (var (invalid, code) in rejected)
        {
            const string path = "invalid-selected-owned-local.ds";
            var rejectedCompilation = DSharpCompiler.Compile(Source(invalid), path);
            Assert.Null(rejectedCompilation.CSharp);
            Assert.Contains(rejectedCompilation.Diagnostics, item => item.Code == code && item.Path == path);
        }

        var compilation = DSharpCompiler.Compile(Source(Selection), "selected-owned-local.ds");
        Assert.True(compilation.CSharp is not null && compilation.Diagnostics.Count == 0 && compilation.RequiresRuntime,
            string.Join("; ", compilation.Diagnostics));
        var caller = Assert.Single(compilation.Actors, actor => actor.Name == "Caller");
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-selected-owned-local-").FullName;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), compilation.CSharp!);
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
            await RunHost(directory, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            await RunHost(directory, Path.Combine(directory, "bin/Release/net11.0/Generated.dll"));
        }
        finally { Directory.Delete(directory, true); }
    }

    private static async Task RunHost(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var standardOutput = process.StandardOutput.ReadToEndAsync();
        var standardError = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("Selected owned-read host timed out.");
        }
        Assert.True(process.ExitCode == 0, await standardOutput + await standardError);
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        var caller = Assembly.GetExecutingAssembly().GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Single(method => method.Name == "CALLER_METHOD");
        var inputType = caller.GetParameters()[1].ParameterType;
        Task<int> Start(Dispatcher dispatcher, bool useMatch, int primary, int fallback, int alternate, int cleanup) =>
            (Task<int>)caller.Invoke(null, [dispatcher,
                Activator.CreateInstance(inputType, useMatch, primary, fallback, alternate, cleanup)!])!;

        await Verify(true, 3, 0, 0, 3);
        await Verify(true, -1, 6, 0, 6);
        await Verify(false, -1, 0, 4, 4);
        await Reject(typeof(DivideByZeroException), 0, 0);
        await Reject(typeof(DivideByZeroException), 100, 0);
        await Reject(typeof(OverflowException), 4, 1);
        await Reject(typeof(OverflowException), 100, 1);

        async Task Verify(bool useMatch, int primary, int fallback, int alternate, int expected)
        {
            var dispatcher = new Dispatcher();
            var answer = await Start(dispatcher, useMatch, primary, fallback, alternate, 0);
            if (answer != expected || !dispatcher.Values.SequenceEqual([expected]))
                throw new InvalidOperationException($"Expected one Invoke with {expected}, got result {answer}.");
        }

        async Task Reject(Type expected, int divisor, int cleanup)
        {
            var dispatcher = new Dispatcher();
            try { await Start(dispatcher, false, -1, 0, divisor, cleanup); }
            catch (Exception failure) when (failure.GetType() == expected && dispatcher.Values.Count == 0) { return; }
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
