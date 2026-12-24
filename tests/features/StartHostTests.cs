using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class StartHostTests
{
    [Fact]
    public async Task StartsGeneratedApplication()
    {
        const string source = """
            module Demo
            import DSharp.Hosting

            interface Reader { async read(): int }
            actor Worker(reader: Reader) { Handle(message: Unit): int { await reader.read() } }

            fn configure(config: ApplicationConfig, reader: ResourceProvider<Reader>): Unit {
                config.Bind(reader)
                config.Register<Worker>()
                ()
            }
            """;
        var compilation = DSharpCompiler.Compile(source, "checked-host.ds");
        Assert.Empty(compilation.Diagnostics);
        Assert.NotNull(compilation.Startup);
        Assert.NotNull(compilation.CSharp);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Missing runtime assembly: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-checked-host-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compilation.CSharp);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"), HostProgram);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Host.csproj"), $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType><AssemblyName>DSR</AssemblyName><TargetFramework>net11.0</TargetFramework>
                    <ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors>
                  </PropertyGroup>
                  <ItemGroup><Reference Include="DSharp.Runtime"><HintPath>{SecurityElement.Escape(runtime)}</HintPath></Reference></ItemGroup>
                </Project>
                """);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "global.json"),
                """{"sdk":{"version":"11.0.100","rollForward":"disable"}}""");
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "NuGet.Config"),
                "<configuration><packageSources><clear/></packageSources></configuration>");
            await Run(directory.FullName, "build", "Host.csproj", "-c", "Release", "--nologo");
            Assert.Contains("checked host verified", await Run(directory.FullName, Path.Combine(directory.FullName, "bin/Release/net11.0/DSR.dll")));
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
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException($"Generated host {arguments[0]} timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, output);
        return output;
    }

    private const string HostProgram = """
        using DSharp.Generated;
        using DSharp.Runtime;
        using Host = DSharp.Runtime.CheckedApplicationHost<DSharp.Generated.__DSharp_Interface_0, DSharp.Generated.__DSharp_Unit, int>;
        using Declaration = DSharp.Runtime.CheckedHostDeclaration<DSharp.Generated.__DSharp_Interface_0, DSharp.Generated.__DSharp_Unit, int>;
        using Reader = DSharp.Generated.__DSharp_Interface_0;
        using Config = DSharp.Generated.__DSharp_Hosting.ApplicationConfig;
        using Unit = DSharp.Generated.__DSharp_Unit;

        const string target = "Demo.Worker";
        const string key = "APP_NUMBER";
        const string profile = "test";
        var since = TimeSpan.FromSeconds(15);
        var schema = new JsonScalarRecordSchema([new("number", JsonRecordFieldKind.Integer)]);
        var settings = new ConfigurationRegistration(schema, [new(profile, null)], [new(key, "number", ConfigurationEnvironmentFormat.Json)]);
        var captureCount = 0;

        var first = new Host();
        var second = new Host();
        var a = new Provider { WaitToOpen = Barrier(), WaitToRead = Barrier() };
        var b = new Provider { WaitToOpen = Barrier() };
        var aStart = Start(first, a, "42");
        var bStart = Start(second, b, "61");
        if (aStart.IsCompleted) throw new Exception($"First startup ended before acquisition: {await aStart}");
        if (bStart.IsCompleted) throw new Exception($"Second startup ended before acquisition: {await bStart}");
        await Task.WhenAll(a.OpenEntered.Task, b.OpenEntered.Task).WaitAsync(since);
        Require(!first.IsReady && !second.IsReady, "early readiness");
        Require(await first.TryRunAsync(target, default) is null && await second.TryRunAsync(target, default) is null, "early admission");
        Require(a.Reads == 0 && b.Reads == 0, "startup ran Handle");
        b.WaitToOpen!.SetResult();
        Require(await bStart.WaitAsync(since) is null && second.IsReady && !first.IsReady, "independent readiness");
        a.WaitToOpen!.SetResult();
        Require(await aStart.WaitAsync(since) is null && first.IsReady, "first host did not become ready");
        Require(a.Opens == 1 && b.Opens == 1 && a.Reads == 0 && b.Reads == 0, "startup work counts");
        Require(await first.TryRunAsync("Other.Worker", default) is null, "unregistered target admitted");
        var late = new Provider();
        var rejectedLate = false;
        try { await Start(first, late, "0").WaitAsync(since); }
        catch (InvalidOperationException) { rejectedLate = true; }
        Require(rejectedLate && late.Opens == 0 && first.IsReady, "late registration changed the frozen host");
        var secondResult = await second.TryRunAsync(target, default).WaitAsync(since);
        Require(secondResult is { HasResult: true, Result: 61 } && b.Reads == 1 && a.Reads == 0, "second provider binding");

        var active = first.TryRunAsync(target, default);
        await a.ReadEntered.Task.WaitAsync(since);
        var stopping = first.StopAsync();
        Require(!first.IsReady && !stopping.IsCompleted && a.Releases == 0, "shutdown released a borrowed provider");
        Require(await first.TryRunAsync(target, default) is null, "shutdown left admission open");
        a.WaitToRead!.SetResult();
        Require(await active.WaitAsync(since) is { HasResult: true, Result: 42 } && a.Reads == 1, "first provider binding");
        Require(await stopping.WaitAsync(since) is { CleanupFailed: false } && ReferenceEquals(stopping, first.StopAsync()), "shutdown result");
        Require(a.Releases == 1 && b.Releases == 0 && second.IsReady, "shutdown was not host-local");
        await second.StopAsync().WaitAsync(since);
        Require(b.Releases == 1, "second provider release count");

        captureCount = 0;
        foreach (var invalid in new Func<Provider, Declaration>[]
        {
            provider => Describe(new Config()),
            provider =>
            {
                var config = new Config();
                Demo.configure(config, provider);
                Demo.configure(config, provider);
                return Describe(config);
            },
            provider => Configure(new Provider())
        })
        {
            var host = new Host();
            var provider = new Provider();
            var error = await Start(host, provider, "10", invalid).WaitAsync(since);
            Require(error is { Kind: HostStartupFailureKind.Registration, CleanupFailed: false }, "invalid registration was accepted");
            Require(captureCount == 0 && provider.Opens == 0 && await host.TryRunAsync(target, default) is null, "invalid registration performed work");
        }

        var badSettings = new Host();
        var untouched = new Provider();
        var validation = await Start(badSettings, untouched, "\"private-setting\"").WaitAsync(since);
        Require(validation is { Kind: HostStartupFailureKind.Configuration, ConfigurationError: not null }, "bad settings accepted");
        Require(untouched.Opens == 0 && await badSettings.TryRunAsync(target, default) is null, "bad settings performed work");
        Require(!validation!.ToString().Contains("private-setting", StringComparison.Ordinal), "configuration value leaked");

        var failedHost = new Host();
        var failedProvider = new Provider { FailOpen = true };
        var failed = await Start(failedHost, failedProvider, "5").WaitAsync(since);
        Require(failed is { Kind: HostStartupFailureKind.Provider, CleanupFailed: false } && failedProvider.Opens == 1 && failedProvider.Releases == 1, "failed factory ownership");
        Require(await failedHost.TryRunAsync(target, default) is null && !failed!.ToString().Contains("private-open", StringComparison.Ordinal), "failed open admitted or leaked");

        using var cancellation = new CancellationTokenSource();
        var cancelledHost = new Host();
        var cancelledProvider = new Provider { WaitToOpen = Barrier(), FailRelease = true };
        var cancelled = Start(cancelledHost, cancelledProvider, "9", cancellationToken: cancellation.Token);
        await cancelledProvider.OpenEntered.Task.WaitAsync(since);
        cancellation.Cancel();
        Require(!cancelled.IsCompleted && cancelledProvider.Releases == 0, "startup did not await the in-flight acquisition");
        cancelledProvider.WaitToOpen!.SetResult();
        var cancellationFailure = await cancelled.WaitAsync(since);
        Require(cancellationFailure is { Kind: HostStartupFailureKind.Cancelled, CleanupFailed: true }, "cleanup replaced the cancellation fault");
        Require(!cancellationFailure!.ToString().Contains("private-release", StringComparison.Ordinal), "cleanup details leaked");
        Require(await cancelledHost.TryRunAsync(target, default) is null && cancelledProvider.Releases == 1 && cancelledProvider.Reads == 0, "cancelled startup admitted or leaked");
        await cancelledHost.StopAsync().WaitAsync(since);
        Require(cancelledProvider.Releases == 1, "cancelled startup released twice");

        Console.WriteLine("checked host verified");

        Task<HostStartupFailure?> Start(Host host, Provider provider, string value,
            Func<Provider, Declaration>? configure = null, CancellationToken cancellationToken = default) =>
            host.StartAsync(provider, configure ?? Configure, settings, profile, Captured(value),
                static (recipe, snapshot, token) => recipe.Open(snapshot, token), cancellationToken);

        IEnumerable<KeyValuePair<string, string>> Captured(string value)
        {
            Interlocked.Increment(ref captureCount);
            yield return new(key, value);
        }

        static Declaration Configure(Provider provider)
        {
            var config = new Config();
            Demo.configure(config, provider);
            return Describe(config);
        }

        static Declaration Describe(Config config)
        {
            var declaration = config.GetDeclaration<Reader, Unit, int>();
            var recipe = declaration.Recipe;
            return new(recipe.Target, recipe.ResourceInterface, declaration.Provider, recipe.RequiresDispatcher,
                recipe.CreateActor, recipe.InvokeHandle);
        }

        static TaskCompletionSource Barrier() => new(TaskCreationOptions.RunContinuationsAsynchronously);
        static void Require(bool valid, string detail) { if (!valid) throw new Exception(detail); }

        sealed class Provider : __DSharp_Hosting.ResourceProvider<Reader>
        {
            internal readonly TaskCompletionSource OpenEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal readonly TaskCompletionSource ReadEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal TaskCompletionSource? WaitToOpen { get; init; }
            internal TaskCompletionSource? WaitToRead { get; init; }
            internal bool FailOpen { get; init; }
            internal bool FailRelease { get; init; }
            internal int Opens;
            internal int Reads;
            internal int Releases;

            internal async ValueTask<OpenedHostProvider<Reader>> Open(JsonScalarRecord snapshot, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Interlocked.Increment(ref Opens);
                var acquired = new OpenedHostProvider<Reader>(new Instance(this, (int)snapshot.ValueAt(0)!), () =>
                {
                    Interlocked.Increment(ref Releases);
                    if (FailRelease) throw new InvalidOperationException("private-release");
                    return ValueTask.CompletedTask;
                });
                try
                {
                    OpenEntered.SetResult();
                    if (WaitToOpen is not null) await WaitToOpen.Task;
                    if (FailOpen) throw new InvalidOperationException("private-open");
                    return acquired;
                }
                catch
                {
                    await acquired.Release();
                    throw;
                }
            }

            private sealed class Instance(Provider owner, int value) : Reader
            {
                public async Task<int> __dsharp_method_read()
                {
                    Interlocked.Increment(ref owner.Reads);
                    owner.ReadEntered.TrySetResult();
                    if (owner.WaitToRead is not null) await owner.WaitToRead.Task;
                    return value;
                }
            }
        }
        """;
}
