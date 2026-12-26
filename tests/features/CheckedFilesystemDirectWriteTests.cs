using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class CheckedFilesystemDirectWriteTests
{
    [Fact]
    public async Task GeneratedActorReleasesPartialDirectWritesWithoutDisturbingItsPeer()
    {
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            return;

        var compilation = DSharpCompiler.Compile("""
            module DirectWrite
            import DSharp.Hosting

            interface Files { async writeNew(name: string, prefix: string, suffix: string): int }
            type Request {
                name: string
                prefix: string
                suffix: string
            }

            actor Writer(files: Files) {
                Handle(message: Request): int {
                    await files.writeNew(message.name, message.prefix, message.suffix)
                }
            }

            fn configure(config: ApplicationConfig, files: ResourceProvider<Files>): Unit {
                config.Bind(files)
                config.Register<Writer>()
                ()
            }
            """, "checked-direct-write.ds");
        Assert.Empty(compilation.Diagnostics);
        Assert.NotNull(compilation.Startup);
        Assert.NotNull(compilation.CSharp);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Missing runtime assembly: {runtime}");

        var directory = Directory.CreateTempSubdirectory("ds-checked-direct-write-");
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
            Assert.Contains("checked filesystem direct write verified", output);
        }
        finally { directory.Delete(recursive: true); }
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

        const string interruptedName = "interrupted.txt";
        const string independentName = "independent.txt";
        const string limitedName = "limited.txt";
        var wait = TimeSpan.FromSeconds(15);
        var root = Directory.CreateDirectory("configured-root").FullName;
        var interruptedPath = Path.Combine(root, interruptedName);
        var independentPath = Path.Combine(root, independentName);
        var limitedPath = Path.Combine(root, limitedName);

        var pause = new WritePause(interruptedName);
        var provider = new Provider(pause);
        var host = new Host();
        var schema = new JsonScalarRecordSchema([new("root", JsonRecordFieldKind.String)]);
        var settings = new ConfigurationRegistration(schema, [new("test", null)], [],
            defaults: JsonSerializer.SerializeToUtf8Bytes(new { root }));

        using var cancellation = new CancellationTokenSource();
        try
        {
            var failure = await host.StartAsync(provider, Configure, settings, "test", [],
                static (owner, snapshot, token) => owner.Open((string)snapshot.ValueAt(0)!, token)).WaitAsync(wait);
            Require(failure is null && host.IsReady && HasOpenDescriptor(root), $"host start failed: {failure}");

            var interrupted = Run(interruptedName, "é", "later", cancellation.Token);
            await pause.FirstChunkWritten.Task.WaitAsync(wait);
            Require(HasOpenDescriptor(interruptedPath), "the interrupted writer did not own a file");
            await CheckBytes(interruptedPath, "é");

            var independent = await Run(independentName, "x", "é").WaitAsync(wait);
            Require(independent is { HasResult: true, Result: 3, HandleException: null, SetupException: null, CleanupException: null },
                "the independent actor did not return its UTF-8 byte count");
            Require(!interrupted.IsCompleted && HasOpenDescriptor(interruptedPath) && !HasOpenDescriptor(independentPath),
                "the peer changed the interrupted attempt's ownership or left its own descriptor open");
            Require(provider.Acquired == 2 && provider.Released == 1, "the two attempts did not release independently");
            await CheckBytes(independentPath, "xé");

            cancellation.Cancel();
            pause.Continue.TrySetResult();
            Require(HandleFailure(await interrupted.WaitAsync(wait)) is OperationCanceledException cancelled &&
                cancelled.CancellationToken == cancellation.Token, "cancellation did not reach the direct write");
            Require(!HasOpenDescriptor(interruptedPath), "the cancelled attempt left its file open");
            await CheckBytes(interruptedPath, "é");

            Require(HandleFailure(await Run(limitedName, "ab", "1234567").WaitAsync(wait)) is ArgumentOutOfRangeException,
                "the writer accepted a chunk beyond the configured byte limit");
            Require(!HasOpenDescriptor(limitedPath), "the byte-limit failure left its file open");
            await CheckBytes(limitedPath, "ab");

            Require(HandleFailure(await Run(interruptedName, "new", "data").WaitAsync(wait)) is IOException
                { Message: "The filesystem capability could not write the file." },
                "repeating a create at a partial destination did not produce a redacted refusal");
            await CheckBytes(interruptedPath, "é");
            Require(provider.Acquired == 4 && provider.Released == 4 && HasOpenDescriptor(root),
                "an attempt released the configured directory or kept its binding");
            Require(Directory.GetFileSystemEntries(root).Select(Path.GetFileName).ToHashSet().SetEquals(
                [interruptedName, independentName, limitedName]), "the configured directory has unexpected entries");
        }
        finally
        {
            pause.Continue.TrySetResult();
            var stopped = await host.StopAsync().WaitAsync(wait);
            Require(!stopped.CleanupFailed && !HasOpenDescriptor(root), "the host did not close its configured directory");
        }
        Console.WriteLine("checked filesystem direct write verified");

        Task<AttemptObservation<int>?> Run(string name, string prefix, string suffix, CancellationToken token = default) =>
            host.TryRunAsync("DirectWrite.Writer", new Request(name, prefix, suffix), token);

        static Declaration Configure(Provider provider)
        {
            var config = new __DSharp_Hosting.ApplicationConfig();
            DirectWrite.configure(config, provider);
            var declared = config.GetDeclaration<Files, Request, int>();
            var recipe = declared.Recipe;
            return new(recipe.Target, recipe.ResourceInterface, declared.Provider, recipe.RequiresDispatcher,
                recipe.CreateActor, recipe.InvokeHandle)
            {
                AcquireAttemptResource = (shared, scope, token) => provider.Acquire((Binding)shared, scope, token)
            };
        }

        static bool HasOpenDescriptor(string path) => Directory.EnumerateFileSystemEntries("/proc/self/fd")
            .Any(descriptor => new FileInfo(descriptor).LinkTarget == path);

        static async Task CheckBytes(string path, string text) =>
            Require((await File.ReadAllBytesAsync(path)).SequenceEqual(Encoding.UTF8.GetBytes(text)),
                $"wrong bytes in {Path.GetFileName(path)}");

        static Exception HandleFailure(AttemptObservation<int>? attempt) =>
            attempt is { HasResult: false, SetupException: null, CleanupException: null, HandleException: { } error }
                ? error
                : throw new InvalidOperationException("the generated actor did not report an isolated Handle failure");

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        sealed record WritePause(string Name)
        {
            internal TaskCompletionSource FirstChunkWritten { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        sealed class Provider(WritePause pause) : __DSharp_Hosting.ResourceProvider<Files>
        {
            internal int Acquired;
            internal int Released;

            internal ValueTask<OpenedHostProvider<Files>> Open(string root, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                var writer = new ConfinedFilesystemWriter(root, 8);
                return ValueTask.FromResult(new OpenedHostProvider<Files>(new Binding(writer, pause, default, shared: true), () =>
                {
                    writer.Dispose();
                    return ValueTask.CompletedTask;
                }));
            }

            internal ValueTask<Files> Acquire(Binding shared, AttemptResourceScope scope, CancellationToken token) =>
                scope.AcquireAsync<Files>(attemptToken =>
                {
                    Interlocked.Increment(ref Acquired);
                    return ValueTask.FromResult<Files>(new Binding(shared.Writer, pause, attemptToken, shared: false));
                }, file =>
                {
                    ((Binding)file).Release();
                    Interlocked.Increment(ref Released);
                    return ValueTask.CompletedTask;
                }, token);
        }

        sealed class Binding(ConfinedFilesystemWriter writer, WritePause pause, CancellationToken token, bool shared) : Files
        {
            private bool released;
            internal ConfinedFilesystemWriter Writer => writer;

            public Task<int> __dsharp_method_writeNew(string name, string prefix, string suffix)
            {
                if (shared || released) throw new InvalidOperationException("the filesystem binding is outside its attempt");
                return writer.WriteNewAsync(name, Chunks(name, prefix, suffix), token);
            }

            private async IAsyncEnumerable<ImmutableArray<byte>> Chunks(string name, string prefix, string suffix)
            {
                yield return ImmutableArray.CreateRange(Encoding.UTF8.GetBytes(prefix));
                if (name == pause.Name && pause.FirstChunkWritten.TrySetResult())
                    await pause.Continue.Task;
                yield return ImmutableArray.CreateRange(Encoding.UTF8.GetBytes(suffix));
            }

            internal void Release() => released = true;
        }
        """;
}
