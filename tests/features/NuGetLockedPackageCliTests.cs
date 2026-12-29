using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using Xunit;

namespace DSharp.Tests;

public sealed class NuGetLockedPackageCliTests
{
    private const string Reference = "DSharp.ManagedProbe@1.0.0";
    private const string ArchiveName = "DSharp.ManagedProbe.1.0.0.nupkg";

    [Fact]
    public async Task CompilesAndExecutesTwiceWithTheReviewedLocalPackage()
    {
        using var workspace = new Workspace();
        await workspace.BuildFixture();
        var lockBytes = File.ReadAllBytes(workspace.Lock);
        var archiveBytes = File.ReadAllBytes(Path.Combine(workspace.Feed, ArchiveName));

        foreach (var directory in new[] { "first output", "second output" })
        {
            var output = Path.Combine(workspace.Root, directory);
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "Directory.Build.props"),
                "<Project><PropertyGroup><AssemblyName>OtherOutput</AssemblyName></PropertyGroup></Project>");

            var result = await workspace.Compile(output);
            Assert.True(result.ExitCode == 0, result.Output + result.Error);
            Assert.Equal(lockBytes, File.ReadAllBytes(Path.Combine(output, "packages.lock.json")));
            var project = File.ReadAllText(Path.Combine(output, "Generated.csproj"));
            Assert.Contains("<RestoreLockedMode>true</RestoreLockedMode>", project, StringComparison.Ordinal);
            Assert.Contains("<PackageReference Include=\"DSharp.ManagedProbe\" Version=\"[1.0.0]\"", project, StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(output, "obj")));
            Assert.False(File.Exists(Path.Combine(output, "NuGet.Config")));

            var binary = Path.Combine(output, "bin", "Debug", "net11.0");
            var context = new AssemblyLoadContext("locked-package-test", isCollectible: true);
            try
            {
                var generated = context.LoadFromAssemblyPath(Path.Combine(binary, "Generated.dll"));
                var answer = generated.GetType("DSharp.Generated.Probe", throwOnError: true)!.GetMethod("answer",
                    BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);
                Assert.NotNull(answer);
                Assert.Equal(42, answer.Invoke(null, null));

                var package = context.LoadFromAssemblyPath(Path.Combine(binary, "ManagedProbe.dll"));
                var add = package.GetType("DSharp.ManagedProbe.Operations", throwOnError: true)!.GetMethod("Add")!;
                Assert.Equal(42, add.Invoke(null, [19, 23]));
            }
            finally { context.Unload(); }
        }

        Assert.Equal(lockBytes, File.ReadAllBytes(workspace.Lock));
        Assert.Equal(archiveBytes, File.ReadAllBytes(Path.Combine(workspace.Feed, ArchiveName)));
    }

    [Fact]
    public async Task RequiresTheWholePackageOptionGroupBeforeSourcePaths()
    {
        using var workspace = new Workspace();
        string[][] invalid =
        [
            ["compile", "--package", Reference, "app.ds", "out"],
            ["compile", "--package-lock", "--package-source", "feed", "app.ds", "out"],
            ["compile", "--package", Reference, "--package", Reference, "app.ds", "out"],
            ["compile", "app.ds", "--package", Reference, "out"],
            ["check", "--package", Reference, "app.ds"],
        ];
        foreach (var arguments in invalid)
            AssertRejected(await workspace.Cli(arguments), 2, "once each before the compile source paths");

        AssertRejected(await workspace.Compile("out", reference: "DSharp.ManagedProbe@1.*"), 1, "approved package");
        AssertRejected(await workspace.Compile("out", source: "https://example.invalid/nuget"), 1, "local path");
        Assert.False(Directory.Exists(Path.Combine(workspace.Root, "out")));
    }

    [Fact]
    public async Task RejectsIncompatibleAndChangedInputsBeforeGeneratingOutput()
    {
        using var workspace = new Workspace();
        var lockText = File.ReadAllText(workspace.Lock);
        AssertRejected(await workspace.Compile("out", lockPath: "absent.json"), 1, "package lock is missing");
        AssertRejected(await workspace.Compile("out"), 1, "approved package archive is missing");

        var otherTarget = Path.Combine(workspace.Root, "target.lock.json");
        File.WriteAllText(otherTarget, lockText.Replace("\"net11.0\"", "\"net10.0\"", StringComparison.Ordinal));
        AssertRejected(await workspace.Compile("out", lockPath: otherTarget), 1, "target only net11.0");

        var otherGraph = Path.Combine(workspace.Root, "graph.lock.json");
        File.WriteAllText(otherGraph, lockText.Replace("\"Direct\"", "\"Transitive\"", StringComparison.Ordinal));
        AssertRejected(await workspace.Compile("out", lockPath: otherGraph), 1, "only the exact direct package");

        File.WriteAllText(Path.Combine(workspace.Feed, ArchiveName), "A benign mismatched fixture.");
        AssertRejected(await workspace.Compile("out"), 1, "reviewed managed archive digest");
        File.Delete(Path.Combine(workspace.Feed, ArchiveName));

        await workspace.BuildFixture();
        var otherHash = Path.Combine(workspace.Root, "content.lock.json");
        var changedLock = lockText.Replace("Zb8MnAN9", "Ab8MnAN9", StringComparison.Ordinal);
        Assert.NotEqual(lockText, changedLock);
        File.WriteAllText(otherHash, changedLock);
        AssertRejected(await workspace.Compile("out", lockPath: otherHash), 1, "content hash does not match");
        Assert.Equal(changedLock, File.ReadAllText(otherHash));
        Assert.Equal(lockText, File.ReadAllText(workspace.Lock));
        Assert.False(Directory.Exists(Path.Combine(workspace.Root, "out")));
    }

    private static void AssertRejected((int ExitCode, string Output, string Error) result, int code, string detail)
    {
        Assert.Equal(code, result.ExitCode);
        Assert.StartsWith("DS0003: ", result.Error, StringComparison.Ordinal);
        Assert.Contains(detail, result.Error, StringComparison.Ordinal);
        Assert.Empty(result.Output);
    }

    private sealed class Workspace : IDisposable
    {
        private readonly string checkout;
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("locked-package-cli-");
        internal string Root => directory.FullName;
        internal string Feed => Path.Combine(Root, "local feed");
        internal string Lock => Path.Combine(Root, "reviewed.lock.json");

        internal Workspace()
        {
            var current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current is not null && !File.Exists(Path.Combine(current.FullName, "DSharp.slnx"))) current = current.Parent;
            Assert.NotNull(current);
            checkout = current.FullName;
            Directory.CreateDirectory(Feed);
            File.Copy(Path.Combine(checkout, "global.json"), Path.Combine(Root, "global.json"));
            File.Copy(Path.Combine(checkout, "tests", "interop-fixtures", "Consumer", "packages.lock.json"), Lock);
            File.WriteAllText(Path.Combine(Root, "app.ds"), "module Probe\nfn answer(): int { 42 }\n");
        }

        internal async Task BuildFixture()
        {
            var emptySource = directory.CreateSubdirectory("empty").FullName;
            var raw = directory.CreateSubdirectory("raw").FullName;
            File.Copy(Path.Combine(checkout, "Directory.Build.props"), Path.Combine(Root, "Directory.Build.props"));
            var inspector = CopyProject("Inspector", "Program.cs");
            var probe = CopyProject("ManagedProbe", "Operations.cs");
            foreach (var project in new[] { inspector, probe })
            {
                await RequireSuccess("restore", project, "--locked-mode", "--source", emptySource, "--packages",
                    Path.Combine(Root, "fixture-packages"), "-p:NuGetAudit=false");
            }
            await RequireSuccess("build", inspector, "--no-restore", "-c", "Release");
            await RequireSuccess("pack", probe, "--no-restore", "-c", "Release", "--output", raw);
            var inspectorAssembly = Path.Combine(Root, "Inspector", "bin", "Release", "net11.0", "Inspector.dll");
            var archive = Path.Combine(Feed, ArchiveName);
            await RequireSuccess(inspectorAssembly, "normalize", Path.Combine(raw, ArchiveName), archive);
            await RequireSuccess(inspectorAssembly, "inspect", archive,
                Path.Combine(checkout, "tests", "interop-fixtures", "ManagedProbe", "expected.sha256"));
        }

        private string CopyProject(string name, string source)
        {
            var original = Path.Combine(checkout, "tests", "interop-fixtures", name);
            var copied = directory.CreateSubdirectory(name).FullName;
            foreach (var file in new[] { name + ".csproj", source, "packages.lock.json" })
                File.Copy(Path.Combine(original, file), Path.Combine(copied, file));
            return Path.Combine(copied, name + ".csproj");
        }

        internal Task<(int ExitCode, string Output, string Error)> Compile(string output, string? reference = null,
            string? lockPath = null, string? source = null) =>
            Cli("compile", "--show-backend-output", "--package", reference ?? Reference, "--package-lock", lockPath ?? Lock,
                "--package-source", source ?? Feed, "app.ds", output);

        internal Task<(int ExitCode, string Output, string Error)> Cli(params string[] arguments) =>
            Dotnet([Path.Combine(checkout, "src", "DSharp.Cli", "bin", "Release", "net11.0", "dsharp.dll"), .. arguments]);

        private async Task RequireSuccess(params string[] arguments)
        {
            var result = await Dotnet(arguments);
            Assert.True(result.ExitCode == 0, result.Output + result.Error);
        }

        private async Task<(int ExitCode, string Output, string Error)> Dotnet(string[] arguments)
        {
            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = Root,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                throw new TimeoutException("Locked package CLI verification timed out.");
            }
            return (process.ExitCode, await stdout, await stderr);
        }

        public void Dispose() => directory.Delete(recursive: true);
    }
}
