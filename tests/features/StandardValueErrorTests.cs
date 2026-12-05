using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class StandardValueErrorTests
{
    [Fact]
    public async Task CasesMatchAndPropagateThroughResult()
    {
        const string source = """
            module Demo
            type Holder { error: ValueError }
            fn classify(value: ValueError): int {
                match value {
                    ValueError.InvalidFormat => 1
                    ValueError.OutOfRange => 2
                    ValueError.NonFinite => 3
                }
            }
            fn outcome(mode: int): Result<int, ValueError> {
                if mode == 0 { Success(42) } else {
                    if mode == 1 { Error(ValueError.InvalidFormat) } else {
                        if mode == 2 { Error(ValueError.OutOfRange) } else { Error(ValueError.NonFinite) }
                    }
                }
            }
            fn forwarded(mode: int): Result<int, ValueError> {
                let value = outcome(mode)?
                Success(value)
            }
            fn bare(): ValueError { OutOfRange }
            fn keep<ValueError>(value: ValueError): ValueError { value }
            fn observed(mode: int): int {
                match forwarded(mode) {
                    Success(value) => value
                    Error(error) => classify(error)
                }
            }
            fn run(): bool {
                let item = Holder { error = ValueError.OutOfRange }
                (observed(0) == 42) && (observed(1) == 1) && (observed(2) == 2) && (observed(3) == 3) &&
                    (classify(item.error) == 2) && (classify(bare()) == 2) && (keep<int>(42) == 42) && (item.error == ValueError.OutOfRange) &&
                    (ValueError.InvalidFormat != ValueError.NonFinite)
            }
            """;
        await WithGenerated(source, type => Assert.Equal(true, Invoke(type, "run")));
    }

    [Fact]
    public async Task UserDeclarationsRetainNamePrecedence()
    {
        const string source = """
            module Demo
            type Other { | OutOfRange }
            fn NonFinite(): int { 7 }
            fn run(): bool {
                (OutOfRange == Other.OutOfRange) && (NonFinite() == 7) &&
                    (ValueError.OutOfRange != ValueError.NonFinite)
            }
            """;
        await WithGenerated(source, type => Assert.Equal(true, Invoke(type, "run")));
    }

    [Fact]
    public async Task AUserValueErrorTypeIsNotReplaced()
    {
        const string source = """
            module Demo
            type ValueError { | Local(int) }
            fn run(): bool { ValueError.Local(42) == ValueError.Local(42) }
            """;
        await WithGenerated(source, type => Assert.Equal(true, Invoke(type, "run")));
    }

    [Fact]
    public async Task StandardTypeKeepsIdentityAcrossImportedModules()
    {
        var compiled = DSharpCompiler.Compile(new[]
        {
            new SourceFile("lib.ds", "module Lib\nfn error(): ValueError { ValueError.OutOfRange }"),
            new SourceFile("app.ds", "module App\nimport Lib\nfn run(): bool { error() == ValueError.OutOfRange }")
        });
        await WithCompilation(compiled, type => Assert.Equal(true, Invoke(type, "run")), "App");
    }

    [Fact]
    public async Task AUserTypeInAnotherModuleDoesNotHideTheStandardType()
    {
        var compiled = DSharpCompiler.Compile(new[]
        {
            new SourceFile("shadow.ds", "module Shadow\ntype ValueError { | Custom }\nfn local(): ValueError { ValueError.Custom }"),
            new SourceFile("clean.ds", "module Clean\nfn standard(): ValueError { ValueError.OutOfRange }"),
            new SourceFile("app.ds", "module App\nimport Clean\nimport Shadow\nfn run(): bool { (Clean.standard() == Clean.standard()) && (Shadow.local() == Shadow.local()) }")
        });
        await WithCompilation(compiled, type => Assert.Equal(true, Invoke(type, "run")), "App");
    }

    [Fact]
    public void InvalidAndNonexhaustiveUsesAreDiagnosed()
    {
        string[] bodies = [
            "fn f(): ValueError { ValueError.Unknown }",
            "fn f(): ValueError { ValueError.OutOfRange(1) }",
            "fn f(value: ValueError): int { match value { ValueError.OutOfRange => 1 } }",
            "fn f(): ValueError { let ValueError = 1\n ValueError.OutOfRange }",
            "fn f(): ValueError { ValueError.NonFinite(1) }"
        ];
        foreach (var body in bodies)
        {
            var compiled = DSharpCompiler.Compile("module Demo\n" + body, "value-error-invalid.ds");
            Assert.Null(compiled.CSharp);
            Assert.NotEmpty(compiled.Diagnostics);
            Assert.All(compiled.Diagnostics, diagnostic => Assert.Equal("value-error-invalid.ds", diagnostic.Path));
        }
    }
    private static object? Invoke(Type type, string name) => type.GetMethod(name,
        BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)!.Invoke(null, null);

    private static Task WithGenerated(string source, Action<Type> verify) =>
        WithCompilation(DSharpCompiler.Compile(source, "value-error.ds"), verify, "Demo");

    private static async Task WithCompilation(Compilation compilation, Action<Type> verify, string module)
    {
        Assert.Empty(compilation.Diagnostics);
        var directory = Path.Combine(Path.GetTempPath(), "dsharp-value-error-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            var csharp = compilation.CSharp!;
            File.WriteAllText(Path.Combine(directory, "Generated.cs"), csharp);
            File.WriteAllText(Path.Combine(directory, "Generated.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup></Project>");
            File.WriteAllText(Path.Combine(directory, "global.json"), "{\"sdk\":{\"version\":\"11.0.100\",\"rollForward\":\"disable\"}}");
            File.WriteAllText(Path.Combine(directory, "NuGet.Config"), "<configuration><packageSources><clear/></packageSources></configuration>");
            var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var arg in new[] { "build", "Generated.csproj", "--nologo", "--verbosity", "quiet" }) start.ArgumentList.Add(arg);
            using var build = Process.Start(start)!;
            var stdout = build.StandardOutput.ReadToEndAsync();
            var stderr = build.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try { await build.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { build.Kill(true); throw new TimeoutException("Generated build timed out."); }
            Assert.True(build.ExitCode == 0, await stdout + await stderr);
            var context = new AssemblyLoadContext("value-error-" + Guid.NewGuid(), isCollectible: true);
            try
            {
                var assembly = context.LoadFromAssemblyPath(Path.Combine(directory, "bin/Debug/net11.0/Generated.dll"));
                verify(assembly.GetType("DSharp.Generated." + module)!);
            }
            finally { context.Unload(); }
        }
        finally { Directory.Delete(directory, true); }
    }
}
