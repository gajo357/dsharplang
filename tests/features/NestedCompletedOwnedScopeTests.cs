using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class NestedCompletedOwnedScopeTests
{
    private const string Common = """
        module Demo
        type Request { first: int
            second: int
            delta: int
            innerCleanup: int
            outerCleanup: int }
        type Output { value: int }
        async fn later(value: int): int { value }
        resource Outer(cleanup: int) {
            async initial(input: int): int { 18 / await later(input) }
            async finish(input: int, delta: int): int { input + await later(delta) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        resource Inner(seed: int, cleanup: int) {
            async read(input: int): int { seed / await later(input) }
            async release(): Unit {
                let checked = 1 / await later(cleanup)
                ()
            }
        }
        actor Worker { Handle(message: Output): int { message.value } }
        """;

    private const string Actor = """
        actor Caller { Handle(message: Request): int {
            let output =
                using outer = Outer(message.outerCleanup) {
                    let first = await outer.initial(message.first)
                    let innerValue =
                        using inner = Inner(first, message.innerCleanup) {
                            await inner.read(message.second)
                        }
                    await outer.finish(innerValue, message.delta)
                }
            await Invoke<Worker>(Output { value = output })
        } }
        """;

    [Fact]
    public async Task CompletedInnerScopeReturnsDataBeforeOuterOperationAndInvoke()
    {
        const string path = "nested-owned-scope.ds";
        const string read = "await inner.read(message.second)";
        const string acquisition = "Inner(first, message.innerCleanup)";
        (string Source, string Code)[] invalid =
        [
            (Actor.Replace(read, "await outer.initial(message.second)", StringComparison.Ordinal), "DS2047"),
            (Actor.Replace(acquisition, "Inner(await later(first), message.innerCleanup)", StringComparison.Ordinal), "DS2047"),
            (Actor.Replace(read, "inner", StringComparison.Ordinal), "DS2041"),
            (Actor.Replace(read, "await Invoke<Worker>(Output { value = first })", StringComparison.Ordinal), "DS2047"),
            (Actor.Replace("await outer.initial(message.first)", "message.first", StringComparison.Ordinal)
                .Replace("await outer.finish(innerValue, message.delta)", "innerValue", StringComparison.Ordinal), "DS2047")
        ];
        foreach (var (source, code) in invalid)
        {
            var rejected = DSharpCompiler.Compile(Common + "\n" + source, path);
            Assert.Null(rejected.CSharp);
            Assert.Contains(rejected.Diagnostics, diagnostic => diagnostic.Code == code && diagnostic.Path == path);
        }

        var compiled = DSharpCompiler.Compile(Common + "\n" + Actor, path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-nested-completed-scopes-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"), Host);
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
            Assert.Contains("nested completed scopes passed", output);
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
            throw new TimeoutException("Generated nested scope host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated nested scope host failed: {output}");
        return output;
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static Task<int> Start(Fake dispatcher, int first, int second, int delta, int innerCleanup, int outerCleanup)
            {
                var actorType = typeof(Program).Assembly.GetTypes().Single(type => type.Name == "__DSharp_Actor_1");
                var handle = actorType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var actor = Activator.CreateInstance(actorType, BindingFlags.Instance | BindingFlags.NonPublic, null, [dispatcher], null)!;
                var message = Activator.CreateInstance(handle.GetParameters()[0].ParameterType, first, second, delta, innerCleanup, outerCleanup)!;
                return (Task<int>)handle.Invoke(actor, [message])!;
            }

            static async Task Main()
            {
                var dispatcher = new Fake();
                var result = await Start(dispatcher, 3, 2, 4, 1, 0).WaitAsync(TimeSpan.FromSeconds(10));
                Require(result == 42 && dispatcher.Calls == 1, "the two scopes must complete before one Invoke");

                await Reject<DivideByZeroException>(0, 2, 4, 1, 0);
                await Reject<DivideByZeroException>(3, 0, 4, 1, 0);
                await Reject<DivideByZeroException>(3, 2, int.MaxValue, 0, 0);
                await Reject<OverflowException>(3, 2, int.MaxValue, 1, 0);
                await Reject<OverflowException>(3, 2, 4, 1, 1);
                await Reject<OverflowException>(3, 2, 4, 0, 1);
                Console.WriteLine("nested completed scopes passed");
            }

            static async Task Reject<T>(int first, int second, int delta, int innerCleanup, int outerCleanup) where T : Exception
            {
                var dispatcher = new Fake();
                try
                {
                    await Start(dispatcher, first, second, delta, innerCleanup, outerCleanup).WaitAsync(TimeSpan.FromSeconds(10));
                    throw new Exception("expected an operation or release fault");
                }
                catch (T) { }
                Require(dispatcher.Calls == 0, "a fault must prevent Invoke");
            }
        }

        sealed class Fake : IActorDispatcher
        {
            public int Calls;

            public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                Calls++;
                if (route.Key != "Demo.Worker" || typeof(TResult) != typeof(int) ||
                    (int)message!.GetType().GetProperty("value")!.GetValue(message)! != 7)
                    throw new Exception("the Invoke message must contain the data from both scopes");
                return Task.FromResult((TResult)(object)42);
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
