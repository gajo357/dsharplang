using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class OwnedListOperationsTests
{
    private const string Common = """
        module Demo
        type Request { entries: List<int>
            divisor: int
            cleanup: int }
        type Output { value: int }
        async fn later(value: int): int { value }
        fn source(entries: List<int>): List<int> { entries }
        fn unrelated(value: int): Unit { () }
        fn emptyRequest(divisor: int, cleanup: int): Request {
            Request { entries = []
                divisor = divisor
                cleanup = cleanup }
        }
        fn twoRequest(first: int, second: int, divisor: int, cleanup: int): Request {
            Request { entries = [first, second]
                divisor = divisor
                cleanup = cleanup }
        }
        resource Batch(cleanup: int) {
            async apply(item: int): Unit {
                let value = await later(item)
                let nonzero = 1 / value
                let checked = 1 + value
                ()
            }
            async finish(divisor: int): int { 36 / await later(divisor) }
            async release(): Unit {
                let checked = 2147483647 + await later(cleanup)
                ()
            }
        }
        actor Worker { Handle(message: Output): int { message.value } }
        """;

    private const string Actor = """
        actor Caller { Handle(message: Request): int {
            let output =
                using batch = Batch(message.cleanup) {
                    for item in message.entries {
                        await batch.apply(item)
                    }
                    await batch.finish(message.divisor)
                }
            await Invoke<Worker>(Output { value = output })
        } }
        """;

    [Fact]
    public async Task OwnedListOperationsCompleteInOrderBeforeInvoke()
    {
        const string path = "owned-list-loop.ds";
        const string operation = "await batch.apply(item)";
        (string Source, string Code)[] invalid =
        [
            (Actor.Replace("in message.entries", "in source(message.entries)", StringComparison.Ordinal), "DS2047"),
            (Actor.Replace(operation, "unrelated(item)", StringComparison.Ordinal), "DS2047"),
            (Actor.Replace(operation, "batch.apply(item)", StringComparison.Ordinal), "DS2041"),
            (Actor.Replace("in message.entries", "in [batch]", StringComparison.Ordinal), "DS2041"),
            (Actor.Replace(operation, "let ignored = await Invoke<Worker>(Output { value = item })\n ()", StringComparison.Ordinal), "DS2047"),
            (Actor.Replace("await batch.finish(message.divisor)", "message.divisor", StringComparison.Ordinal), "DS2047")
        ];
        foreach (var (source, code) in invalid)
        {
            var rejected = DSharpCompiler.Compile(Common + "\n" + source, path);
            Assert.Null(rejected.CSharp);
            Assert.True(rejected.Diagnostics.Any(diagnostic => diagnostic.Code == code && diagnostic.Path == path),
                $"Expected {code} in checked resource loop: {string.Join("; ", rejected.Diagnostics)}");
        }

        var compiled = DSharpCompiler.Compile(Common + "\n" + Actor, path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-owned-list-operations-");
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
            Assert.Contains("owned list operations passed", output);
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
            throw new TimeoutException("Generated list operation host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated list operation host failed: {output}");
        return output;
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            static readonly Type[] Types = typeof(Program).Assembly.GetTypes();

            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static object Request(string factory, params object[] args) =>
                Types.SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic |
                        BindingFlags.Static | BindingFlags.DeclaredOnly))
                    .Single(method => method.Name == factory).Invoke(null, args)!;

            static Task<int> Start(Fake dispatcher, object request)
            {
                var actorType = Types.Single(type => type.Name == "__DSharp_Actor_1");
                var handle = actorType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var actor = Activator.CreateInstance(actorType, BindingFlags.Instance | BindingFlags.NonPublic, null, [dispatcher], null)!;
                return (Task<int>)handle.Invoke(actor, [request])!;
            }

            static async Task Main()
            {
                foreach (var request in new[] { Request("emptyRequest", 6, 0), Request("twoRequest", 2, 3, 6, 0) })
                {
                    var dispatcher = new Fake();
                    var result = await Start(dispatcher, request).WaitAsync(TimeSpan.FromSeconds(10));
                    Require(result == 42 && dispatcher.Calls == 1, "both list shapes must reach one Invoke");
                }

                await Reject<DivideByZeroException>(Request("twoRequest", 0, int.MaxValue, 6, 0));
                await Reject<OverflowException>(Request("twoRequest", int.MaxValue, 0, 6, 0));
                await Reject<DivideByZeroException>(Request("twoRequest", 2, 0, 6, 0));
                await Reject<DivideByZeroException>(Request("emptyRequest", 0, 0));
                await Reject<OverflowException>(Request("twoRequest", 0, 2, 6, 1));
                await Reject<OverflowException>(Request("twoRequest", 2, 3, 6, 1));
                Console.WriteLine("owned list operations passed");
            }

            static async Task Reject<T>(object request) where T : Exception
            {
                var dispatcher = new Fake();
                try
                {
                    await Start(dispatcher, request).WaitAsync(TimeSpan.FromSeconds(10));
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
                    (int)message!.GetType().GetProperty("value")!.GetValue(message)! != 6)
                    throw new Exception("the Invoke message must contain the required operation result");
                return Task.FromResult((TResult)(object)42);
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
