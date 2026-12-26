using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class CheckedFilesystemBindingTests
{
    private const string FilesInterface = """
        interface Files { async replace(name: string, contents: string): int }
        """;

    [Fact]
    public async Task GeneratedActorUsesAnOwnedConfinedFilesystemBinding()
    {
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            return;

        var compilation = DSharpCompiler.Compile($$"""
            module Demo
            import DSharp.Hosting

            {{FilesInterface}}
            type Request {
                name: string
                contents: string
            }
            actor Writer(files: Files) {
                Handle(message: Request): int { await files.replace(message.name, message.contents) }
            }

            fn configure(config: ApplicationConfig, files: ResourceProvider<Files>): Unit {
                config.Bind(files)
                config.Register<Writer>()
                ()
            }
            """, "checked-filesystem.ds");
        Assert.Empty(compilation.Diagnostics);
        Assert.NotNull(compilation.Startup);
        Assert.NotNull(compilation.CSharp);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Missing runtime assembly: {runtime}");

        var directory = Directory.CreateTempSubdirectory("ds-checked-filesystem-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compilation.CSharp);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"), HostProgram);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Host.csproj"), $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType><AssemblyName>DSR</AssemblyName><TargetFramework>net11.0</TargetFramework>
                    <UseAppHost>false</UseAppHost><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>
                    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
                  </PropertyGroup>
                  <ItemGroup><Reference Include="DSharp.Runtime"><HintPath>{SecurityElement.Escape(runtime)}</HintPath></Reference></ItemGroup>
                </Project>
                """);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "global.json"),
                """{"sdk":{"version":"11.0.100","rollForward":"disable"}}""");
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "NuGet.Config"),
                "<configuration><packageSources><clear/></packageSources></configuration>");

            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = directory.FullName, RedirectStandardOutput = true, RedirectStandardError = true,
                ArgumentList = { "run", "--project", "Host.csproj", "--configuration", "Release" }
            };
            using var process = Process.Start(start)!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
                throw;
            }
            var output = await stdout + await stderr;
            Assert.True(process.ExitCode == 0, output);
            Assert.Contains("checked filesystem binding verified", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Theory]
    [InlineData("actor Writer { Handle(message: Files): int { 0 } }", "DS2042")]
    [InlineData("type Request { files: Files }\nactor Writer { Handle(message: Request): int { 0 } }", "DS2015")]
    [InlineData("actor Writer(files: Files) { Handle(message: Unit): Files { files } }", "DS2042")]
    [InlineData("actor Writer(files: Files) { Handle(message: Unit): int { let escaped = files\n 0 } }", "DS2041")]
    public void ActorCannotMoveTheFilesystemBindingIntoData(string actor, string code)
    {
        const string path = "filesystem-escape.ds";
        var compilation = DSharpCompiler.Compile($"module Demo\n{FilesInterface}\n{actor}", path);
        Assert.Null(compilation.CSharp);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code &&
            diagnostic.Path == path && diagnostic.Span.Line >= 3);
    }

    private const string HostProgram = """
        using System.Collections.Immutable;
        using System.Text;
        using System.Text.Json;
        using DSharp.Generated;
        using DSharp.Runtime;
        using Files = DSharp.Generated.__DSharp_Interface_0;
        using Request = DSharp.Generated.__DSharp_Record_0;
        using Host = DSharp.Runtime.CheckedApplicationHost<DSharp.Generated.__DSharp_Interface_0, DSharp.Generated.__DSharp_Record_0, int>;
        using Declaration = DSharp.Runtime.CheckedHostDeclaration<DSharp.Generated.__DSharp_Interface_0, DSharp.Generated.__DSharp_Record_0, int>;

        const string target = "Demo.Writer";
        const string firstName = "first.txt";
        const string secondName = "second.txt";
        const string cancelledName = "cancelled.txt";
        const string blockedName = "existing-directory";
        var wait = TimeSpan.FromSeconds(15);
        var root = Directory.CreateDirectory("configured-root").FullName;
        var outside = Path.GetFullPath("outside.txt");
        await File.WriteAllTextAsync(outside, "original");
        var blocked = Directory.CreateDirectory(Path.Combine(root, blockedName)).FullName;
        var child = Path.Combine(blocked, "child.txt");
        await File.WriteAllTextAsync(child, "keep");

        var firstGate = new OperationGate();
        var secondGate = new OperationGate();
        var cancelledGate = new OperationGate();
        var provider = new Provider(new Dictionary<string, OperationGate>
        {
            [firstName] = firstGate, [secondName] = secondGate, [cancelledName] = cancelledGate
        });
        var host = new Host();
        var schema = new JsonScalarRecordSchema([new("root", JsonRecordFieldKind.String)]);
        var settings = new ConfigurationRegistration(schema, [new("test", null)], [],
            defaults: JsonSerializer.SerializeToUtf8Bytes(new { root }));
        HostShutdownResult stopped;
        try
        {
            var failure = await host.StartAsync(provider, Configure, settings, "test", [],
                static (owner, snapshot, token) => owner.Open((string)snapshot.ValueAt(0)!, token)).WaitAsync(wait);
            Require(failure is null && host.IsReady && provider.Opened == 1, $"host start failed: {failure}");

            var first = Run(firstName, "aé");
            var second = Run(secondName, "later");
            await Task.WhenAll(firstGate.Entered.Task, secondGate.Entered.Task).WaitAsync(wait);
            Require(provider.Acquired == 2 && provider.Released == 0 && firstGate.Binding != secondGate.Binding,
                "overlapping operations did not own separate attempt bindings");
            firstGate.Proceed.SetResult();
            CheckResult(await first.WaitAsync(wait), 3);
            Require(provider.Released == 1 && !second.IsCompleted, "one attempt released its peer");
            secondGate.Proceed.SetResult();
            CheckResult(await second.WaitAsync(wait), 5);
            Require(await File.ReadAllTextAsync(Path.Combine(root, firstName)) == "aé" &&
                await File.ReadAllTextAsync(Path.Combine(root, secondName)) == "later", "generated results mixed file data");

            using var cancellation = new CancellationTokenSource();
            var cancelled = Run(cancelledName, "cancel", cancellation.Token);
            await cancelledGate.Entered.Task.WaitAsync(wait);
            cancellation.Cancel();
            cancelledGate.Proceed.SetResult();
            var error = CheckFailure(await cancelled.WaitAsync(wait));
            Require(error is OperationCanceledException cancelledCall && cancelledCall.CancellationToken == cancellation.Token &&
                !File.Exists(Path.Combine(root, cancelledName)),
                "the cancelled call acquired a destination");

            var denied = CheckFailure(await Run("../outside.txt", "wrong").WaitAsync(wait));
            Require(denied is ArgumentException && await File.ReadAllTextAsync(outside) == "original",
                "the replacement escaped the configured directory");
            var blockedError = CheckFailure(await Run(blockedName, "wrong").WaitAsync(wait));
            Require(blockedError is IOException && blockedError.Message == "The filesystem capability could not replace the file." &&
                await File.ReadAllTextAsync(child) == "keep", "failed publication changed or disclosed the destination");

            CheckResult(await Run(firstName, "aé").WaitAsync(wait), 3);
            Require(await File.ReadAllTextAsync(Path.Combine(root, firstName)) == "aé" &&
                Directory.GetFileSystemEntries(root).Select(Path.GetFileName).ToHashSet().SetEquals([firstName, secondName, blockedName]),
                "repeat or failure left unexpected filesystem data");
            Require(provider.Acquired == 6 && provider.Released == 6 && provider.Closed == 0, "attempt ownership was lost");
        }
        finally
        {
            firstGate.Proceed.TrySetResult();
            secondGate.Proceed.TrySetResult();
            cancelledGate.Proceed.TrySetResult();
            stopped = await host.StopAsync().WaitAsync(wait);
        }
        Require(!stopped.CleanupFailed && provider.Closed == 1, "the host did not release its configured capability");
        Require(await Run(firstName, "closed").WaitAsync(wait) is null, "the stopped host admitted work");
        Console.WriteLine("checked filesystem binding verified");

        Task<AttemptObservation<int>?> Run(string name, string contents, CancellationToken token = default) =>
            host.TryRunAsync(target, new Request(name, contents), token);

        static Declaration Configure(Provider provider)
        {
            var config = new __DSharp_Hosting.ApplicationConfig();
            Demo.configure(config, provider);
            var declared = config.GetDeclaration<Files, Request, int>();
            var recipe = declared.Recipe;
            return new(recipe.Target, recipe.ResourceInterface, declared.Provider, recipe.RequiresDispatcher,
                recipe.CreateActor, recipe.InvokeHandle)
            {
                AcquireAttemptResource = (shared, scope, token) => provider.Acquire((FileBinding)shared, scope, token)
            };
        }

        static void CheckResult(AttemptObservation<int>? attempt, int expected) =>
            Require(attempt is { HasResult: true, SetupException: null, HandleException: null, CleanupException: null } &&
                attempt.Result == expected, $"the generated Handle did not return {expected}: {attempt?.HandleException}");

        static Exception CheckFailure(AttemptObservation<int>? attempt)
        {
            if (attempt is { HasResult: false, SetupException: null, HandleException: { } error, CleanupException: null })
                return error;
            throw new InvalidOperationException("the generated Handle did not report an isolated failure");
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        sealed class OperationGate
        {
            internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal TaskCompletionSource Proceed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal int Binding;
        }

        sealed class Provider(IReadOnlyDictionary<string, OperationGate> gates) : __DSharp_Hosting.ResourceProvider<Files>
        {
            internal int Opened;
            internal int Closed;
            internal int Acquired;
            internal int Released;

            internal ValueTask<OpenedHostProvider<Files>> Open(string root, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                var capability = new ConfinedFilesystemReplacer(root, 32);
                Opened++;
                return ValueTask.FromResult(new OpenedHostProvider<Files>(new FileBinding(capability, gates, 0, default), () =>
                {
                    capability.Dispose();
                    Closed++;
                    return ValueTask.CompletedTask;
                }));
            }

            internal async ValueTask<Files> Acquire(FileBinding shared, AttemptResourceScope scope, CancellationToken token) =>
                await scope.AcquireAsync(
                    attemptToken => ValueTask.FromResult(new FileBinding(shared.Capability, gates,
                        Interlocked.Increment(ref Acquired), attemptToken)),
                    binding => { binding.Release(); Interlocked.Increment(ref Released); return ValueTask.CompletedTask; }, token);
        }

        sealed class FileBinding(ConfinedFilesystemReplacer capability, IReadOnlyDictionary<string, OperationGate> gates,
            int bindingId, CancellationToken token) : Files
        {
            private bool released;
            internal ConfinedFilesystemReplacer Capability => capability;

            public async Task<int> __dsharp_method_replace(string name, string contents)
            {
                if (bindingId == 0 || released) throw new InvalidOperationException("filesystem binding is outside its attempt");
                if (gates.TryGetValue(name, out var control) && !control.Entered.Task.IsCompleted)
                {
                    control.Binding = bindingId;
                    control.Entered.SetResult();
                    await control.Proceed.Task;
                }
                var bytes = ImmutableArray.CreateRange(Encoding.UTF8.GetBytes(contents));
                await capability.ReplaceAsync(name, bytes, token);
                return bytes.Length;
            }

            internal void Release()
            {
                if (released) throw new InvalidOperationException("filesystem binding released twice");
                released = true;
            }
        }
        """;
}
