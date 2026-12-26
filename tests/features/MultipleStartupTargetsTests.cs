using System.Diagnostics;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class MultipleStartupTargetsTests
{
    private static readonly SourceFile Business = new("business.ds", """
        module Business
        interface Reader { read(): int }
        interface Other { read(): int }
        actor Worker(reader: Reader) { Handle(message: Unit): int { reader.read() } }
        actor Candidate(reader: Reader) {
            canHandle(message: Unit): bool { true }
            Handle(message: Unit): int { reader.read() + 1 }
        }
        actor CandidateOnly {
            canHandle(message: Unit): bool { false }
            Handle(message: Unit): int { 0 }
        }
        actor Describe(reader: Reader) { Handle(message: Unit): string { "ready" } }
        actor Wrong(reader: Other) { Handle(message: Unit): int { reader.read() } }
        """);

    private static readonly SourceFile Peer = new("peer.ds", """
        module Peer
        import Business
        actor Worker(reader: Reader) { Handle(message: Unit): int { reader.read() + 2 } }
        """);

    private static SourceFile Entry(string registrations) => new("startup.ds", $$"""
        module Demo
        import DSharp.Hosting
        import Business
        import Peer
        fn configure(config: ApplicationConfig, reader: ResourceProvider<Reader>): Unit {
            config.Bind(reader)
            {{registrations}}
            ()
        }
        """);

    [Fact]
    public async Task DeclaresIndependentTypedTargetsInOneStartupEntry()
    {
        var entry = Entry("""
            config.Register<Business.Worker>().SpecializeWith<Candidate>().SpecializeWith<CandidateOnly>()
            config.Register<Candidate>()
            config.Register<Peer.Worker>()
            config.Register<Describe>()
            """);
        var result = DSharpCompiler.Compile([entry, Business, Peer]);
        Assert.Empty(result.Diagnostics);
        Assert.Null(result.Startup);
        Assert.Equal(new[] { "Business.Worker", "Business.Candidate", "Peer.Worker", "Business.Describe" },
            result.StartupTargets.Select(recipe => recipe.Actor.Name));
        Assert.Equal(new[] { "int", "int", "int", "string" }, result.StartupTargets.Select(recipe => recipe.Actor.ResultType));
        Assert.Equal(new[] { "Business.Candidate", "Business.CandidateOnly" },
            result.StartupTargets[0].Specializations.Select(candidate => candidate.Actor.Name));
        Assert.All(result.StartupTargets.Skip(1), recipe => Assert.Empty(recipe.Specializations));
        Assert.All(result.StartupTargets, recipe =>
        {
            Assert.Equal("Business.Reader", recipe.ResourceInterface);
            Assert.Equal(entry.Path, recipe.RegistrationSource.Path);
            Assert.Equal("Register", entry.Text.Substring(recipe.RegistrationSource.Span.Start, recipe.RegistrationSource.Span.Length));
        });
        Assert.Equal(4, result.StartupTargets.Select(recipe => recipe.RegistrationSource.Span.Start).Distinct().Count());

        var directory = Directory.CreateTempSubdirectory("dsharp-multi-target-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), result.CSharp);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"), Host);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework>
                    <UseAppHost>false</UseAppHost><ImplicitUsings>enable</ImplicitUsings>
                    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
                  </PropertyGroup>
                </Project>
                """);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "global.json"),
                """{"sdk":{"version":"11.0.100","rollForward":"disable"}}""");
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "NuGet.Config"),
                "<configuration><packageSources><clear/></packageSources></configuration>");

            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = directory.FullName, RedirectStandardOutput = true, RedirectStandardError = true,
                ArgumentList = { "run", "--project", "Generated.csproj", "--configuration", "Release" }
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
            Assert.Contains("multiple startup declarations verified", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Theory]
    [InlineData("config.Register<Business.Candidate>()\nconfig.Register<Candidate>()", "Duplicate startup registration")]
    [InlineData("config.Register<Candidate>()\nconfig.Register<Wrong>()", "requires a resource binding for 'Business.Other'")]
    public void ValidatesEveryExplicitTarget(string registrations, string expected)
    {
        var result = DSharpCompiler.Compile([Entry(registrations), Business, Peer]);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("DS2049", diagnostic.Code);
        Assert.Equal("startup.ds", diagnostic.Path);
        Assert.Contains(expected, diagnostic.Message);
        Assert.Null(result.CSharp);
        Assert.Empty(result.StartupTargets);
    }

    private const string Host = """
        using DSharp.Generated;
        using Reader = DSharp.Generated.__DSharp_Interface_0;
        using Unit = DSharp.Generated.__DSharp_Unit;

        var provider = new Provider(41);
        var alternate = new Provider(75);
        var first = new __DSharp_Hosting.ApplicationConfig();
        var second = new __DSharp_Hosting.ApplicationConfig();
        Refused(() => first.GetDeclaration<Reader, Unit, int>("Business.Worker"));
        Demo.configure(first, provider);
        Demo.configure(second, alternate);
        var worker = first.GetDeclaration<Reader, Unit, int>("Business.Worker");
        var candidate = first.GetDeclaration<Reader, Unit, int>("Business.Candidate");
        var peer = first.GetDeclaration<Reader, Unit, int>("Peer.Worker");
        var describe = first.GetDeclaration<Reader, Unit, string>("Business.Describe");
        Require(worker.Recipe.Target == "Business.Worker" && peer.Recipe.Target == "Peer.Worker" &&
            candidate.Recipe.Target == "Business.Candidate" && describe.Recipe.Target == "Business.Describe");
        Require(worker.Recipe.ActorType != peer.Recipe.ActorType && worker.Recipe.Specializations.Count == 2 &&
            worker.Recipe.Specializations[0].ActorType == candidate.Recipe.ActorType && candidate.Recipe.Specializations.Count == 0);
        Require(ReferenceEquals(worker.Provider, provider) && ReferenceEquals(candidate.Provider, provider) &&
            ReferenceEquals(peer.Provider, provider) && ReferenceEquals(describe.Provider, provider));
        Require(ReferenceEquals(second.GetDeclaration<Reader, Unit, int>("Business.Candidate").Provider, alternate));
        Refused(() => first.GetDeclaration<Reader, Unit, int>("Business.CandidateOnly"));
        Refused(() => first.GetDeclaration<Reader, Unit, int>("business.Worker"));
        Refused(() => first.GetDeclaration<Reader, Unit, int>("Business.Describe"));
        Refused(() => first.GetDeclaration<Reader, Unit, string>());
        Refused(() => Demo.configure(first, alternate));
        Require(ReferenceEquals(first.GetDeclaration<Reader, Unit, int>("Peer.Worker"), peer));
        Require(provider.Reads == 0 && alternate.Reads == 0);

        Require(await worker.Recipe.InvokeHandle(worker.Recipe.CreateActor(provider, null), default) == 41);
        Require(await candidate.Recipe.InvokeHandle(candidate.Recipe.CreateActor(provider, null), default) == 42);
        Require(await peer.Recipe.InvokeHandle(peer.Recipe.CreateActor(provider, null), default) == 43);
        Require(await describe.Recipe.InvokeHandle(describe.Recipe.CreateActor(provider, null), default) == "ready");
        Require(provider.Reads == 3 && alternate.Reads == 0);
        Console.WriteLine("multiple startup declarations verified");

        static void Require(bool condition)
        {
            if (!condition) throw new InvalidOperationException("Incorrect startup declaration.");
        }

        static void Refused(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("An invalid startup operation succeeded.");
        }

        sealed class Provider(int value) : __DSharp_Hosting.ResourceProvider<Reader>, Reader
        {
            internal int Reads { get; private set; }
            public int __dsharp_method_read() { Reads++; return value; }
        }
        """;
}
