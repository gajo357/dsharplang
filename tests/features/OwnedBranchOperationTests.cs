using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class OwnedBranchOperationTests
{
    private const string Declarations = """
        module Demo
        type Request { enabled: bool
            first: int
            mode: int
            alternate: int
            divisor: int
            cleanup: int }
        type Work { value: int }
        fn choose(): bool { true }
        fn other(value: int): Unit { () }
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
        """;

    private const string ValueBranch = """
        if message.enabled {
            await reader.write(message.first)
            match message.mode {
                value when value > 0 => await reader.read(value)
                _ => await reader.read(message.divisor)
            }
        } else {
            await reader.write(message.alternate)
            await reader.read(message.divisor)
        }
        """;

    private const string UnitBranch = """
        if message.enabled {
            await reader.write(message.first)
            ()
        } else {
            await reader.write(message.alternate)
            ()
        }
        message.divisor
        """;

    private static string Actor(string name, string body) => $$"""
        actor {{name}} {
            Handle(message: Request): int {
                let value =
                    using reader = Reader(message.cleanup) {
                        {{body}}
                    }
                await Invoke<Worker>(Work { value = value })
            }
        }
        """;

    [Fact]
    public async Task BranchOperationsRunInOrderBeforeTheOwnedScopeCompletes()
    {
        (string Body, string Code)[] rejected =
        [
            (ValueBranch.Replace("message.enabled", "choose()", StringComparison.Ordinal), "DS2047"),
            (ValueBranch.Replace("await reader.write(message.first)", "other(message.first)", StringComparison.Ordinal), "DS2047"),
            (ValueBranch.Replace("await reader.write(message.first)",
                "let divisor = message.first\n await reader.write(divisor)", StringComparison.Ordinal), "DS2047"),
            (ValueBranch.Replace("await reader.write(message.first)",
                "using second = Reader(0) { await second.write(message.first) }", StringComparison.Ordinal), "DS2047"),
            (ValueBranch.Replace("await reader.write(message.first)", "reader.write(message.first)", StringComparison.Ordinal), "DS2041"),
            (ValueBranch.Replace("await reader.write(message.first)", "await Invoke<Audit>(Work { value = 0 })", StringComparison.Ordinal), "DS2047"),
            (UnitBranch.Replace(" else {\n    await reader.write(message.alternate)\n    ()\n}", "", StringComparison.Ordinal), "DS2047")
        ];
        foreach (var (body, code) in rejected)
        {
            const string path = "invalid-owned-branch-operation.ds";
            var result = DSharpCompiler.Compile(Declarations + "\n" + Actor("Caller", body), path);
            Assert.Null(result.CSharp);
            Assert.True(result.Diagnostics.Any(item => item.Code == code && item.Path == path),
                $"Expected {code}: {string.Join("; ", result.Diagnostics)}");
        }

        var source = string.Join("\n", Declarations, Actor("ValueCaller", ValueBranch), Actor("UnitCaller", UnitBranch));
        var compiled = DSharpCompiler.Compile(source, "owned-branch-operations.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        var valueCaller = Assert.Single(compiled.Actors, actor => actor.Name == "ValueCaller");
        var unitCaller = Assert.Single(compiled.Actors, actor => actor.Name == "UnitCaller");

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-owned-branch-").FullName;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory, "Program.cs"), Host
                .Replace("VALUE_CALLER", valueCaller.ImplementationName, StringComparison.Ordinal)
                .Replace("UNIT_CALLER", unitCaller.ImplementationName, StringComparison.Ordinal));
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
        catch (OperationCanceledException) { process.Kill(entireProcessTree: true); throw new TimeoutException("Owned branch operation host timed out."); }
        Assert.True(process.ExitCode == 0, await stdout + await stderr);
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        var methods = Assembly.GetExecutingAssembly().GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .ToArray();
        var valueCaller = methods.Single(method => method.Name == "VALUE_CALLER");
        var unitCaller = methods.Single(method => method.Name == "UNIT_CALLER");
        var inputType = valueCaller.GetParameters()[1].ParameterType;
        Task<int> Start(MethodInfo method, Dispatcher dispatcher, bool enabled, int first, int mode, int alternate, int divisor, int cleanup) =>
            (Task<int>)method.Invoke(null, [dispatcher,
                Activator.CreateInstance(inputType, enabled, first, mode, alternate, divisor, cleanup)!])!;

        await Verify(valueCaller, true, 2, 3, 0, 0, 24);
        await Verify(valueCaller, true, 3, 0, 0, 4, 18);
        await Verify(valueCaller, false, 0, -1, 2, 6, 12);
        await Verify(unitCaller, true, 2, 0, 0, 19, 19);
        await Verify(unitCaller, false, 0, 0, 3, 23, 23);

        await Reject(valueCaller, typeof(DivideByZeroException), true, 0, 0, 0, -1, 0);
        await Reject(valueCaller, typeof(OverflowException), false, 0, 0, 2, -1, 0);
        await Reject(valueCaller, typeof(OverflowException), true, 0, 0, 0, 4, 1);
        await Reject(unitCaller, typeof(DivideByZeroException), false, 0, 0, 0, 5, 0);

        async Task Verify(MethodInfo method, bool enabled, int first, int mode, int alternate, int divisor, int expected)
        {
            var dispatcher = new Dispatcher();
            var answer = await Start(method, dispatcher, enabled, first, mode, alternate, divisor, 0);
            if (answer != expected || !dispatcher.Values.SequenceEqual([expected]))
                throw new InvalidOperationException($"Expected one Invoke with {expected}, got {answer}.");
        }

        async Task Reject(MethodInfo method, Type expected, bool enabled, int first, int mode, int alternate, int divisor, int cleanup)
        {
            var dispatcher = new Dispatcher();
            try { await Start(method, dispatcher, enabled, first, mode, alternate, divisor, cleanup); }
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
