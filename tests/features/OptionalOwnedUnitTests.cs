using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class OptionalOwnedUnitTests
{
    private const string Conditional = "if message.writeFirst { await reader.write(message.firstDivisor) }";

    private const string Match = """
        match message.mode {
            1 => await reader.write(message.matchDivisor)
            _ => ()
        }
        """;

    private const string Read = "await reader.read(message.readDivisor)";

    private static string Source(string conditional, string match, string result = Read) => $$"""
        module Demo
        type Request { writeFirst: bool
            firstDivisor: int
            mode: int
            matchDivisor: int
            readDivisor: int
            cleanup: int }
        type Work { value: int }
        fn choose(): bool { true }
        fn other(): Unit { () }
        async fn complete(value: int): int { value }
        resource Reader(cleanup: int) {
            async write(divisor: int): Unit {
                let ignored = await complete(72 / divisor)
                ()
            }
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
        actor Audit { Handle(message: Work): Unit { () } }
        actor Caller {
            Handle(message: Request): int {
                let value =
                    using reader = Reader(message.cleanup) {
                        {{conditional}}
                        {{match}}
                        {{result}}
                    }
                await Invoke<Worker>(Work { value = value })
            }
        }
        """;

    [Fact]
    public async Task OptionalOwnedOperationsKeepARequiredReadBeforeInvoke()
    {
        (string Source, string Code)[] rejected =
        [
            (Source(Conditional.Replace("message.writeFirst", "choose()", StringComparison.Ordinal), Match), "DS2047"),
            (Source(Conditional, Match.Replace("_ => ()", "_ => other()", StringComparison.Ordinal)), "DS2047"),
            (Source(Conditional, Match.Replace("await reader.write(message.matchDivisor)",
                "using other = Reader(0) { await other.write(message.matchDivisor) }", StringComparison.Ordinal)), "DS2047"),
            (Source(Conditional.Replace("await reader.write", "reader.write", StringComparison.Ordinal), Match), "DS2041"),
            (Source(Conditional, Match.Replace("_ => ()",
                "_ => await Invoke<Audit>(Work { value = 0 })", StringComparison.Ordinal)), "DS2047"),
            (Source(Conditional.Replace("await reader.write(message.firstDivisor)", "()", StringComparison.Ordinal), Match), "DS2047"),
            (Source(Conditional, Match, "17"), "DS2047")
        ];
        foreach (var (source, code) in rejected)
        {
            const string path = "invalid-optional-owned-unit.ds";
            var failure = DSharpCompiler.Compile(source, path);
            Assert.Null(failure.CSharp);
            Assert.True(failure.Diagnostics.Any(item => item.Code == code && item.Path == path),
                $"Expected {code}: {string.Join("; ", failure.Diagnostics)}");
        }

        var compiled = DSharpCompiler.Compile(Source(Conditional, Match), "optional-owned-unit.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        var caller = Assert.Single(compiled.Actors, actor => actor.Name == "Caller");

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime missing: {runtime}");
        var directory = Directory.CreateTempSubdirectory("dsharp-optional-owned-unit-").FullName;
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
            throw new TimeoutException("Optional owned Unit host timed out.");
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
        Task<int> Start(Dispatcher dispatcher, bool writeFirst, int firstDivisor, int mode, int matchDivisor, int readDivisor, int cleanup) =>
            (Task<int>)caller.Invoke(null, [dispatcher,
                Activator.CreateInstance(inputType, writeFirst, firstDivisor, mode, matchDivisor, readDivisor, cleanup)!])!;

        await Verify(false, 0, 0, 0, 3, 24);
        await Verify(true, 2, 0, 0, 4, 18);
        await Verify(false, 0, 1, 2, 6, 12);
        await Verify(true, 2, 1, 3, 8, 9);
        await Reject(typeof(DivideByZeroException), true, 0, 0, 0, -1, 0);
        await Reject(typeof(DivideByZeroException), false, 0, 1, 0, -1, 0);
        await Reject(typeof(DivideByZeroException), false, 0, 0, 0, 0, 0);
        await Reject(typeof(OverflowException), false, 0, 0, 0, 4, 1);
        await Reject(typeof(OverflowException), true, 0, 0, 0, 4, 1);

        async Task Verify(bool writeFirst, int firstDivisor, int mode, int matchDivisor, int readDivisor, int expected)
        {
            var dispatcher = new Dispatcher();
            var answer = await Start(dispatcher, writeFirst, firstDivisor, mode, matchDivisor, readDivisor, 0);
            if (answer != expected || !dispatcher.Values.SequenceEqual([expected]))
                throw new InvalidOperationException($"Expected one Invoke with {expected}, got {answer}.");
        }

        async Task Reject(Type expected, bool writeFirst, int firstDivisor, int mode, int matchDivisor, int readDivisor, int cleanup)
        {
            var dispatcher = new Dispatcher();
            try { await Start(dispatcher, writeFirst, firstDivisor, mode, matchDivisor, readDivisor, cleanup); }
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
