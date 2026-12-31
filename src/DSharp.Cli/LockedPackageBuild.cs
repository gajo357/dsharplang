using System.Diagnostics;
using System.Text.Json;

internal static class LockedPackageBuild
{
    private const string ProjectFile = "Generated.csproj";
    private const string LockFile = "packages.lock.json";
    private const string NuGetConfig = "NuGet.Config";
    private const string Framework = LockedPackageReference.Framework;

    internal static async Task<int> RunAsync(LockedPackageReference package, string source, byte[]? runtimeAssembly,
        string outputDirectory, bool showBackendOutput, Stream output, Stream error)
    {
        var stage = Directory.CreateTempSubdirectory("dsharp-package-");
        try
        {
            var feed = stage.CreateSubdirectory("feed");
            var cache = stage.CreateSubdirectory("packages");
            File.WriteAllBytes(Path.Combine(feed.FullName, LockedPackageReference.ArchiveName), package.ArchiveBytes);
            File.WriteAllBytes(Path.Combine(stage.FullName, LockFile), package.LockBytes);
            File.WriteAllText(Path.Combine(stage.FullName, "Generated.cs"), source);
            File.WriteAllText(Path.Combine(stage.FullName, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}\n");
            File.WriteAllText(Path.Combine(stage.FullName, ProjectFile), Project(runtimeAssembly is not null));
            if (runtimeAssembly is not null)
                File.WriteAllBytes(Path.Combine(stage.FullName, "DSharp.Runtime.dll"), runtimeAssembly);
            File.WriteAllText(Path.Combine(stage.FullName, NuGetConfig), """
                <configuration>
                  <packageSources><clear/><add key="reviewed-local" value="feed"/></packageSources>
                  <fallbackPackageFolders><clear/></fallbackPackageFolders>
                </configuration>
                """);

            // Restore and build never evaluate the caller's output directory.
            var restore = Start(stage.FullName, cache.FullName, "restore", "--locked-mode", "--configfile", NuGetConfig,
                "--source", feed.FullName, "--packages", cache.FullName, "-p:RestoreFallbackFolders=", "-p:NuGetAudit=false");
            var result = await BackendBuildRunner.RunAsync(restore, showBackendOutput, output, error);
            if (result != 0) return result;
            if (!File.ReadAllBytes(Path.Combine(stage.FullName, LockFile)).AsSpan().SequenceEqual(package.LockBytes))
                throw new InvalidDataException("Locked restore changed the supplied package lock.");
            CheckSelectedAsset(Path.Combine(stage.FullName, "obj", "project.assets.json"));

            var build = Start(stage.FullName, cache.FullName, "build", "--no-restore", "--configuration", "Debug", "--nologo");
            result = await BackendBuildRunner.RunAsync(build, showBackendOutput, output, error);
            if (result == 0) Publish(stage.FullName, Path.GetFullPath(outputDirectory), package, runtimeAssembly is not null);
            return result;
        }
        finally
        {
            stage.Delete(recursive: true);
        }
    }

    private static string Project(bool includeRuntime)
    {
        var runtime = includeRuntime
            ? "\n    <Reference Include=\"DSharp.Runtime\"><HintPath>DSharp.Runtime.dll</HintPath></Reference>"
            : "";
        return $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{Framework}</TargetFramework>
                <RestoreLockedMode>true</RestoreLockedMode>
                <CopyLocalLockFileAssemblies>true</CopyLocalLockFileAssemblies>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="{LockedPackageReference.Id}" Version="[{LockedPackageReference.Version}]" />{runtime}
              </ItemGroup>
            </Project>
            """ + "\n";
    }

    private static ProcessStartInfo Start(string stage, string cache, string operation, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = stage };
        start.Environment["NUGET_PACKAGES"] = cache;
        start.ArgumentList.Add(operation);
        start.ArgumentList.Add(ProjectFile);
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        start.ArgumentList.Add("-p:ImportDirectoryBuildProps=false");
        start.ArgumentList.Add("-p:ImportDirectoryBuildTargets=false");
        start.ArgumentList.Add("-p:ImportDirectoryPackagesProps=false");
        return start;
    }

    private static void CheckSelectedAsset(string path)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            var targets = document.RootElement.GetProperty("targets");
            var target = targets.GetProperty(Framework);
            var package = target.GetProperty(LockedPackageReference.Id + "/" + LockedPackageReference.Version);
            if (targets.EnumerateObject().Count() == 1 && target.EnumerateObject().Count() == 1 &&
                HasExactlyManagedAsset(package.GetProperty("compile")) && HasExactlyManagedAsset(package.GetProperty("runtime")))
                return;
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException("Locked restore did not select the approved managed asset for " + Framework + ".", error);
        }
        throw new InvalidDataException("Locked restore did not select the approved managed asset for " + Framework + ".");
    }

    private static bool HasExactlyManagedAsset(JsonElement assets) =>
        assets.EnumerateObject().Count() == 1 && assets.TryGetProperty(LockedPackageReference.ManagedAsset, out _);

    private static void Publish(string stage, string output, LockedPackageReference package, bool includeRuntime)
    {
        var buildDirectory = Path.Combine("bin", "Debug", Framework);
        var files = Directory.GetFiles(Path.Combine(stage, buildDirectory))
            .Select(path => Path.Combine(buildDirectory, Path.GetFileName(path)))
            .Concat([ProjectFile, "Generated.cs", "global.json"]).ToList();
        if (includeRuntime) files.Add("DSharp.Runtime.dll");

        var pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (files.Any(file => string.Equals(Path.Combine(output, file), package.LockPath, pathComparison)))
            throw new InvalidDataException("The package lock path conflicts with a generated output path.");

        var outputLock = Path.Combine(output, LockFile);
        if (File.Exists(outputLock))
        {
            var existing = new FileInfo(outputLock);
            if (existing.Length != package.LockBytes.Length || !File.ReadAllBytes(outputLock).AsSpan().SequenceEqual(package.LockBytes))
                throw new InvalidDataException("The output directory already contains a different package lock.");
        }
        else
        {
            Directory.CreateDirectory(output);
            File.Copy(Path.Combine(stage, LockFile), outputLock);
        }

        Directory.CreateDirectory(Path.Combine(output, buildDirectory));
        foreach (var file in files) File.Copy(Path.Combine(stage, file), Path.Combine(output, file), overwrite: true);
    }
}
