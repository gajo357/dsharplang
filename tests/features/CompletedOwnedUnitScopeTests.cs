using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class CompletedOwnedUnitScopeTests
{
    private const string Common = """
        module Demo
        type Request { first: int
            second: int
            cleanup: int
            secondCleanup: int }
        async fn later(value: int): int { value }
        fn unrelated(): Unit { () }
        resource Writer(cleanup: int) {
            async write(input: int): Unit {
                let value = await later(input)
                let checked = 1 / value
                ()
            }
            async release(): Unit {
                let value = await later(cleanup)
                let checked = 2147483647 + value
                ()
            }
        }
        actor Worker { Handle(message: Request): int { message.first } }
        """;

    private const string CompletedScopes = """
        using first = Writer(message.cleanup) {
            await first.write(message.first)
        }
        using second = Writer(message.secondCleanup) {
            await second.write(message.second)
        }
        await Invoke<Worker>(message)
        """;

    private static string Source(string body) =>
        Common + "\nactor Caller { Handle(message: Request): int {\n" + body + "\n} }";

    [Fact]
    public async Task CompletedUnitScopesRunInOrderBeforeActorInvoke()
    {
        const string path = "completed-owned-unit-scope.ds";
        (string Body, string Code)[] invalid =
        [
            ("unrelated()\n await Invoke<Worker>(message)", "DS2047"),
            ("using writer = Writer(0) { unrelated() }\n await Invoke<Worker>(message)", "DS2047"),
            ("using writer = Writer(0) { () }\n await Invoke<Worker>(message)", "DS2047"),
            ("using writer = Writer(0) { writer.write(message.first) }\n await Invoke<Worker>(message)", "DS2041"),
            ("using writer = Writer(0)\n await writer.write(message.first)\n await Invoke<Worker>(message)", "DS2047"),
            ("using writer = Writer(0) { await Invoke<Worker>(message) }", "DS2047")
        ];
        foreach (var (body, code) in invalid)
        {
            var result = DSharpCompiler.Compile(Source(body), path);
            Assert.Null(result.CSharp);
            Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == code && diagnostic.Path == path);
        }

        var compiled = DSharpCompiler.Compile(Source(CompletedScopes), path);
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0 && compiled.RequiresRuntime,
            string.Join("; ", compiled.Diagnostics));
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-completed-owned-unit-");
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
            Assert.Contains("completed Unit scopes passed", output);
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
            throw new TimeoutException("Generated Unit scope host timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Generated Unit scope host failed: {output}");
        return output;
    }

    private const string Host = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

            static Task<int> Start(Fake dispatcher, int first, int second, int cleanup, int secondCleanup)
            {
                var actorType = typeof(Program).Assembly.GetTypes().Single(type => type.Name == "__DSharp_Actor_1");
                var handle = actorType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var actor = Activator.CreateInstance(actorType, BindingFlags.Instance | BindingFlags.NonPublic, null, [dispatcher], null)!;
                var message = Activator.CreateInstance(handle.GetParameters().Single().ParameterType, first, second, cleanup, secondCleanup)!;
                return (Task<int>)handle.Invoke(actor, [message])!;
            }

            static async Task Main()
            {
                var dispatcher = new Fake();
                var pending = Start(dispatcher, 7, 3, 0, 0);
                await dispatcher.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Require(dispatcher.Calls == 1 && !pending.IsCompleted, "only one Invoke may await the dispatcher");
                dispatcher.Result.SetResult(42);
                Require(await pending.WaitAsync(TimeSpan.FromSeconds(10)) == 42, "Invoke must return the dispatcher result");

                await Reject<DivideByZeroException>(0, 3, 0, 0);
                await Reject<DivideByZeroException>(7, 0, 0, 0);
                await Reject<OverflowException>(0, 3, 1, 0);
                await Reject<OverflowException>(7, 0, 1, 0);
                await Reject<OverflowException>(7, 3, 0, 1);
                await Reject<OverflowException>(7, 0, 0, 1);
                Console.WriteLine("completed Unit scopes passed");
            }

            static async Task Reject<T>(int first, int second, int cleanup, int secondCleanup) where T : Exception
            {
                var dispatcher = new Fake();
                try
                {
                    await Start(dispatcher, first, second, cleanup, secondCleanup).WaitAsync(TimeSpan.FromSeconds(10));
                    throw new Exception("expected a scope fault");
                }
                catch (T) { }
                Require(dispatcher.Calls == 0, "an operation or release failure must prevent Invoke");
            }
        }

        sealed class Fake : IActorDispatcher
        {
            public int Calls;
            public readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource<int> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task<TResult> Invoke<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message)
            {
                Calls++;
                var shape = message!.GetType();
                if (route.Key != "Demo.Worker" || typeof(TResult) != typeof(int) ||
                    (int)shape.GetProperty("first")!.GetValue(message)! != 7 ||
                    (int)shape.GetProperty("second")!.GetValue(message)! != 3 ||
                    (int)shape.GetProperty("cleanup")!.GetValue(message)! != 0 ||
                    (int)shape.GetProperty("secondCleanup")!.GetValue(message)! != 0)
                    throw new Exception("wrong route or message");
                Entered.SetResult();
                return (Task<TResult>)(object)Result.Task;
            }

            public Task<InvocationReceipt> Dispatch<TMessage, TResult>(ActorRoute<TMessage, TResult> route, TMessage message) => throw new Exception("unexpected Dispatch");
            public Task<PublicationReceipt> Publish<TMessage>(MessageContract<TMessage> contract, TMessage message) => throw new Exception("unexpected Publish");
        }
        """;
}
