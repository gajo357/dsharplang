using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class CheckedFilesystemCapabilityTests
{
    [Fact]
    public async Task GeneratedActorSharesOnlyTheConfiguredOperationsOnOneOpenedDirectory()
    {
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            return;

        var compilation = DSharpCompiler.Compile("""
            module FilesystemCapability
            import DSharp.Hosting

            interface Files {
                async read(name: string): string
                async replace(name: string, contents: string): string
                async create(name: string, contents: string): string
            }
            type Request {
                operation: string
                name: string
                contents: string
            }

            actor FileActor(files: Files) {
                Handle(message: Request): string {
                    if message.operation == "read" {
                        await files.read(message.name)
                    } else {
                        if message.operation == "replace" {
                            await files.replace(message.name, message.contents)
                        } else {
                            await files.create(message.name, message.contents)
                        }
                    }
                }
            }

            fn configure(config: ApplicationConfig, files: ResourceProvider<Files>): Unit {
                config.Bind(files)
                config.Register<FileActor>()
                ()
            }
            """, "checked-filesystem-capability.ds");
        Assert.Empty(compilation.Diagnostics);
        Assert.NotNull(compilation.Startup);
        Assert.NotNull(compilation.CSharp);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Missing runtime assembly: {runtime}");

        var directory = Directory.CreateTempSubdirectory("ds-filesystem-capability-");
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
            Assert.Contains("configured filesystem capability verified", output);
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
        using Host = DSharp.Runtime.CheckedApplicationHost<DSharp.Generated.__DSharp_Interface_0, DSharp.Generated.__DSharp_Record_0, string>;
        using Declaration = DSharp.Runtime.CheckedHostDeclaration<DSharp.Generated.__DSharp_Interface_0, DSharp.Generated.__DSharp_Record_0, string>;

        var wait = TimeSpan.FromSeconds(15);
        var root = Directory.CreateDirectory("configured-root").FullName;
        var moved = Path.GetFullPath("opened-root");
        var first = Path.Combine(moved, "first.txt");
        var second = Path.Combine(moved, "second.txt");
        var shadow = Path.Combine(root, "first.txt");
        await File.WriteAllTextAsync(shadow, "état");
        await File.WriteAllTextAsync(Path.Combine(root, "second.txt"), "peer");
        await File.WriteAllTextAsync("outside.txt", "outside");
        const ConfinedFilesystemOperations allowed = ConfinedFilesystemOperations.Read | ConfinedFilesystemOperations.Replace;

        foreach (var (operations, maximumBytes) in new[] { ((ConfinedFilesystemOperations)0, 8),
            (allowed | (ConfinedFilesystemOperations)8, 8), (allowed, 0) })
        {
            var invalid = new Host();
            var failure = await Start(invalid, operations, maximumBytes);
            Require(failure is { Kind: HostStartupFailureKind.Provider, CleanupFailed: false } &&
                !invalid.IsReady && OpenDescriptors(root) == 0 && await Run(invalid, "read", "first.txt") is null,
                "invalid configuration opened a capability or admitted an attempt");
            await invalid.StopAsync().WaitAsync(wait);
        }

        var host = new Host();
        try
        {
            Require(await Start(host, allowed, 8) is null && host.IsReady && OpenDescriptors(root) == 1,
                "the host did not own exactly one configured directory descriptor");
            Directory.Move(root, moved);
            Directory.CreateDirectory(root);
            await File.WriteAllTextAsync(shadow, "shadow");

            var reads = await Task.WhenAll(Run(host, "read", "first.txt"), Run(host, "read", "second.txt")).WaitAsync(wait);
            var retained = Result(reads[0]);
            Require(retained == "état" && Result(reads[1]) == "peer" &&
                OpenDescriptors(first) == 0 && OpenDescriptors(second) == 0, "the overlapping reads did not return their own closed results");

            Require(Fault(await Run(host, "create", "denied.txt", "no")) is UnauthorizedAccessException &&
                !File.Exists(Path.Combine(moved, "denied.txt")), "a disabled operation created a file");
            Require(Fault(await Run(host, "read", "../outside.txt")) is IOException
                { Message: "The filesystem capability could not read the file." }, "an outside name was not refused and redacted");
            Require(Result(await Run(host, "replace", "first.txt", "new")) == "new" &&
                await File.ReadAllTextAsync(first) == "new" && await File.ReadAllTextAsync(shadow) == "shadow" && retained == "état",
                "the replacement did not stay on the opened directory or changed a completed read");
            Require(OpenDescriptors(root) == 0 && OpenDescriptors(moved) == 1 &&
                Directory.GetFileSystemEntries(moved).Length == 2, "an operation leaked a descriptor or staging entry");
        }
        finally
        {
            var stopped = await host.StopAsync().WaitAsync(wait);
            Require(!stopped.CleanupFailed && OpenDescriptors(moved) == 0, "shutdown did not release the configured root");
        }
        Require(await Run(host, "read", "first.txt") is null, "the stopped host still admitted work");

        var creator = new Host();
        try
        {
            Require(await Start(creator, ConfinedFilesystemOperations.Create, 8) is null, "the create-only host did not start");
            Require(Result(await Run(creator, "create", "created.txt", "é")) == "é" &&
                await File.ReadAllTextAsync(Path.Combine(root, "created.txt")) == "é", "enabled creation did not complete");
            Require(Fault(await Run(creator, "read", "created.txt")) is UnauthorizedAccessException &&
                Fault(await Run(creator, "replace", "first.txt", "no")) is UnauthorizedAccessException &&
                await File.ReadAllTextAsync(shadow) == "shadow", "the create-only host used a disabled operation");
        }
        finally
        {
            var stopped = await creator.StopAsync().WaitAsync(wait);
            Require(!stopped.CleanupFailed && OpenDescriptors(root) == 0, "the create-only host kept its root");
        }
        Console.WriteLine("configured filesystem capability verified");

        Task<HostStartupFailure?> Start(Host instance, ConfinedFilesystemOperations operations, int maximumBytes)
        {
            var schema = new JsonScalarRecordSchema([new("root", JsonRecordFieldKind.String)]);
            var settings = new ConfigurationRegistration(schema, [new("test", null)], [],
                defaults: JsonSerializer.SerializeToUtf8Bytes(new { root }));
            return instance.StartAsync(new Provider(operations, maximumBytes), Configure, settings, "test", [],
                static (provider, snapshot, token) => provider.Open((string)snapshot.ValueAt(0)!, token)).WaitAsync(wait);
        }

        Task<AttemptObservation<string>?> Run(Host instance, string operation, string name, string contents = "") =>
            instance.TryRunAsync("FilesystemCapability.FileActor", new Request(operation, name, contents)).WaitAsync(wait);

        static Declaration Configure(Provider provider)
        {
            var config = new __DSharp_Hosting.ApplicationConfig();
            FilesystemCapability.configure(config, provider);
            var declared = config.GetDeclaration<Files, Request, string>();
            var recipe = declared.Recipe;
            return new(recipe.Target, recipe.ResourceInterface, declared.Provider, recipe.RequiresDispatcher,
                recipe.CreateActor, recipe.InvokeHandle)
            {
                AcquireAttemptResource = (resource, _, token) => ValueTask.FromResult<Files>(((Binding)resource).ForAttempt(token))
            };
        }

        static int OpenDescriptors(string path) => Directory.EnumerateFileSystemEntries("/proc/self/fd")
            .Count(descriptor => new FileInfo(descriptor).LinkTarget == path);

        static string Result(AttemptObservation<string>? attempt) =>
            attempt is { HasResult: true, Result: { } result, SetupException: null, HandleException: null, CleanupException: null }
                ? result : throw new InvalidOperationException("the actor did not complete", attempt?.HandleException);

        static Exception Fault(AttemptObservation<string>? attempt) =>
            attempt is { HasResult: false, HandleException: { } fault, SetupException: null, CleanupException: null }
                ? fault : throw new InvalidOperationException("the actor did not report an isolated failure");

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        sealed class Provider(ConfinedFilesystemOperations operations, int maximumBytes) : __DSharp_Hosting.ResourceProvider<Files>
        {
            internal ValueTask<OpenedHostProvider<Files>> Open(string root, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                var resource = new ConfinedFilesystemResource(root, operations, maximumBytes);
                return ValueTask.FromResult(new OpenedHostProvider<Files>(new Binding(resource, new ReadPair(), token), () =>
                {
                    resource.Dispose();
                    return ValueTask.CompletedTask;
                }));
            }
        }

        sealed class ReadPair
        {
            private int completed;
            private readonly TaskCompletionSource both = new(TaskCreationOptions.RunContinuationsAsynchronously);

            internal Task CompleteAsync(CancellationToken token)
            {
                if (Interlocked.Increment(ref completed) == 2) both.SetResult();
                return both.Task.WaitAsync(token);
            }
        }

        sealed class Binding(ConfinedFilesystemResource resource, ReadPair reads, CancellationToken token) : Files
        {
            internal Binding ForAttempt(CancellationToken attemptToken) => new(resource, reads, attemptToken);

            public async Task<string> __dsharp_method_read(string name)
            {
                var bytes = await resource.ReadAsync(name, token);
                await reads.CompleteAsync(token);
                return Encoding.UTF8.GetString(bytes.AsSpan());
            }

            public async Task<string> __dsharp_method_replace(string name, string contents)
            {
                await resource.ReplaceAsync(name, [.. Encoding.UTF8.GetBytes(contents)], token);
                return contents;
            }

            public async Task<string> __dsharp_method_create(string name, string contents)
            {
                await resource.WriteNewAsync(name, Chunk(contents), token);
                return contents;
            }

            private static async IAsyncEnumerable<ImmutableArray<byte>> Chunk(string contents)
            {
                await Task.Yield();
                yield return [.. Encoding.UTF8.GetBytes(contents)];
            }
        }
        """;
}
