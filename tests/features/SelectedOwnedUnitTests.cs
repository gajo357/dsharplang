using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class SelectedOwnedUnitTests
{
    private const string Declarations = """
        module Demo
        type Request { useMatch: bool
            pick: int
            fallback: int
            alternate: int
            divisor: int
            cleanup: int }
        type Work { value: int }
        fn choose(): bool { true }
        fn other(input: int): Unit { () }
        async fn complete(value: int): int { value }
        resource Reader(cleanup: int) {
            async write(input: int): Unit {
                let ignored = await complete(72 / input)
                ()
            }
            async read(divisor: int): int { await complete(72 / divisor) }
            async release(): Unit {
                let ignored = await complete(2147483647 + cleanup)
                ()
            }
        }
        actor Worker { Handle(message: Work): int { message.value } }
        """;

    private const string Selection = """
        if message.useMatch {
            match message.pick {
                value when value > 0 => await reader.write(value)
                _ => await reader.write(message.fallback)
            }
        } else {
            await reader.write(message.alternate)
        }
        """;

    private static string Source(string selection) => $$"""
        {{Declarations}}
        actor Caller {
            Handle(message: Request): int {
                let value =
                    using reader = Reader(message.cleanup) {
                        {{selection}}
                        await reader.read(message.divisor)
                    }
                await Invoke<Worker>(Work { value = value })
            }
        }
        """;

    [Fact]
    public async Task ChosenUnitOperationCompletesBeforeReadAndInvoke()
    {
        (string Original, string Invalid, string Code)[] rejected =
        [
            ("message.useMatch", "choose()", "DS2047"),
            ("await reader.write(value)", "other(value)", "DS2047"),
            ("await reader.write(message.alternate)",
                "using second = Reader(0) { await second.write(message.alternate) }", "DS2047"),
            ("await reader.write(value)", "reader.write(value)", "DS2041"),
            ("reader.write", "reader.read", "DS2002"),
            ("await reader.write(message.fallback)", "await Invoke<Worker>(Work { value = message.fallback })", "DS2047")
        ];
        foreach (var (original, replacement, code) in rejected)
        {
            const string path = "invalid-selected-unit.ds";
            var source = Source(Selection.Replace(original, replacement, StringComparison.Ordinal));
            var failed = DSharpCompiler.Compile(source, path);
            Assert.Null(failed.CSharp);
            Assert.True(failed.Diagnostics.Any(item => item.Code == code && item.Path == path),
                $"Expected {code} for {replacement}: {string.Join("; ", failed.Diagnostics)}");
        }

        var compiled = DSharpCompiler.Compile(Source(Selection), "selected-unit.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-selected-unit-").FullName;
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
        catch (OperationCanceledException) { process.Kill(entireProcessTree: true); throw new TimeoutException("Selected Unit host timed out."); }
        Assert.True(process.ExitCode == 0, await stdout + await stderr);
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        var caller = Assembly.GetExecutingAssembly().GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Single(method => method.Name == "CALLER_METHOD");
        var inputType = caller.GetParameters()[1].ParameterType;
        Task<int> Start(Dispatcher dispatcher, bool useMatch, int pick, int fallback, int alternate, int divisor, int cleanup) =>
            (Task<int>)caller.Invoke(null, [dispatcher,
                Activator.CreateInstance(inputType, useMatch, pick, fallback, alternate, divisor, cleanup)!])!;

        await Verify(true, 3, 0, 0, 4, 18);
        await Verify(true, -1, 6, 0, 6, 12);
        await Verify(false, -1, 0, 4, 8, 9);
        await Reject(typeof(DivideByZeroException), 0, 4, 0);
        await Reject(typeof(DivideByZeroException), 4, 0, 0);
        await Reject(typeof(OverflowException), 4, 4, 1);
        await Reject(typeof(OverflowException), 0, 4, 1);

        async Task Verify(bool useMatch, int pick, int fallback, int alternate, int divisor, int expected)
        {
            var dispatcher = new Dispatcher();
            var answer = await Start(dispatcher, useMatch, pick, fallback, alternate, divisor, 0);
            if (answer != expected || !dispatcher.Values.SequenceEqual([expected]))
                throw new InvalidOperationException($"Expected one Invoke with {expected}, got result {answer}.");
        }

        async Task Reject(Type expected, int alternate, int divisor, int cleanup)
        {
            var dispatcher = new Dispatcher();
            try { await Start(dispatcher, false, -1, 0, alternate, divisor, cleanup); }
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
