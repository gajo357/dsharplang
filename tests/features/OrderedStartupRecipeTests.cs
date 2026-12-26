using System.Diagnostics;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class OrderedStartupRecipeTests
{
    private const string Actors = """
        module Business
        interface Reader { read(): int }
        interface Other { read(): int }
        type Message { number: int }
        type Unrelated { number: int }
        actor Fallback(reader: Reader) { Handle(message: Message): int { reader.read() } }
        actor First {
            canHandle(message: Message): bool { message.number > 0 }
            Handle(message: Message): int { message.number }
        }
        actor Second(dependency: Reader) {
            canHandle(message: Message): bool { message.number == 0 }
            Handle(message: Message): int { dependency.read() }
        }
        """;

    private const string Chain = """
        config.Register<Business.Fallback>()
            .SpecializeWith<Second>()
            .SpecializeWith<Business.First>()
        """;

    private static SourceFile Entry(string body, string imports = "") => new("startup.ds", $$"""
        module Demo
        import DSharp.Hosting
        import Business
        {{imports}}
        fn configure(config: ApplicationConfig, reader: ResourceProvider<Reader>): Unit {
            config.Bind(reader)
            {{body}}
            ()
        }
        """);

    [Fact]
    public async Task GeneratedStartupKeepsImportedCandidatesInSourceOrderAndDeclaresInertMetadata()
    {
        var startup = Entry(Chain);
        var actors = new SourceFile("actors.ds", Actors);
        var result = DSharpCompiler.Compile([startup, actors]);
        Assert.Empty(result.Diagnostics);
        var recipe = Assert.IsType<BoundStartupRecipe>(result.Startup);
        Assert.Equal("Business.Fallback", recipe.Actor.Name);
        Assert.Equal("Business.Message", recipe.Actor.InputType);
        Assert.Equal("int", recipe.Actor.ResultType);
        Assert.Collection(recipe.Specializations,
            candidate => AssertCandidate(candidate, "Business.Second", "Business.Reader"),
            candidate => AssertCandidate(candidate, "Business.First"));
        Assert.True(recipe.Specializations[0].RegistrationSource.Span.Start < recipe.Specializations[1].RegistrationSource.Span.Start);
        Assert.Empty(Assert.IsType<BoundStartupRecipe>(DSharpCompiler.Compile([Entry("config.Register<Fallback>()"), actors]).Startup).Specializations);

        void AssertCandidate(BoundStartupSpecialization item, string identity, params string[] dependencies)
        {
            Assert.Equal(identity, item.Actor.Name);
            Assert.Equal(dependencies, item.Actor.Dependencies.Select(dependency => dependency.Type));
            Assert.Equal(recipe.Actor.InputType, item.Actor.InputType);
            Assert.Equal(recipe.Actor.ResultType, item.Actor.ResultType);
            CheckLocation(item.RegistrationSource, startup, "SpecializeWith");
            CheckLocation(item.PredicateSource, actors, "canHandle");
            CheckLocation(new(item.Actor.SourcePath, item.Actor.HandleSpan), actors, "Handle");
        }

        var directory = Directory.CreateTempSubdirectory("dsharp-order-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), result.CSharp);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"), Host);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType>
                    <TargetFramework>net11.0</TargetFramework>
                    <UseAppHost>false</UseAppHost>
                  </PropertyGroup>
                </Project>
                """);
            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = directory.FullName,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                ArgumentList = { "run", "--project", "Generated.csproj" }
            };
            using var process = Process.Start(start)!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { process.Kill(true); throw; }
            Assert.True(process.ExitCode == 0, $"{await stdout}{await stderr}");
            Assert.Contains("ordered recipe verified", await stdout);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Theory]
    [InlineData("config.Register<Fallback>().SpecializeWith<Unknown>()", "declared actor type")]
    [InlineData("config.Register<Fallback>().SpecializeWith<Reader>()", "declared actor type")]
    [InlineData("config.Register<Fallback>().SpecializeWith<Business.Fallback>()", "cannot specialize itself")]
    [InlineData("config.Register<Fallback>().SpecializeWith<First>().SpecializeWith<Business.First>()", "Duplicate specialization")]
    [InlineData("config.Register<Fallback>().SpecializeWith()", "one explicit actor type")]
    [InlineData("config.Register<Fallback>().SpecializeWith<First, Second>()", "one explicit actor type")]
    [InlineData("config.Register<Fallback>().SpecializeWith<First>(config.Register<Fallback>())", "no value arguments")]
    [InlineData("let chain = config.Register<Fallback>().SpecializeWith<First>()", "top-level Bind and Register")]
    [InlineData("let inspect = () => config.Register<Fallback>().SpecializeWith<First>()", "top-level Bind and Register")]
    [InlineData("config.SpecializeWith<First>()", "top-level Bind and Register")]
    [InlineData("config.Register<Fallback>().SpecializeWith<First>().Register<Fallback>()", "top-level Bind and Register")]
    public void RejectsInvalidChainsAtTheStartupSite(string body, string message) =>
        AssertRejected([Entry(body), new("actors.ds", Actors)], "startup.ds", message);

    [Theory]
    [InlineData("Handle(message: Message): int { 1 }", "startup.ds", "synchronous canHandle")]
    [InlineData("async canHandle(message: Message): bool { true } Handle(message: Message): int { 1 }", "actors.ds", "synchronous canHandle")]
    [InlineData("canHandle(message: Unrelated): bool { true } Handle(message: Message): int { 1 }", "actors.ds", "exact Handle input and bool")]
    [InlineData("canHandle(message: Message): int { 1 } Handle(message: Message): int { 1 }", "actors.ds", "exact Handle input and bool")]
    [InlineData("canHandle(message: Message): bool { true } Handle(message: Unrelated): int { 1 }", "startup.ds", "exact Handle input and result")]
    [InlineData("canHandle(message: Message): bool { true } Handle(message: Message): bool { true }", "startup.ds", "exact Handle input and result")]
    public void RequiresTheExactHandleAndPredicateContracts(string methods, string path, string message) =>
        AssertRejected([Entry("config.Register<Fallback>().SpecializeWith<Candidate>()"),
            new("actors.ds", Actors + "\nactor Candidate { " + methods + " }")], path, message);

    [Fact]
    public void RequiresAProviderForEveryCandidateDependency()
    {
        var actor = new SourceFile("actors.ds", Actors + """

            actor Candidate(dependency: Other) {
                canHandle(message: Message): bool { true }
                Handle(message: Message): int { dependency.read() }
            }
            """);
        AssertRejected([Entry("config.Register<Fallback>().SpecializeWith<Candidate>()"), actor], "startup.ds", "requires a resource binding");
    }

    [Fact]
    public void RequiresExplicitQualificationForAmbiguousImportedCandidates()
    {
        var actor = new SourceFile("other.ds", """
            module OtherModule
            import Business
            actor First {
                canHandle(message: Message): bool { true }
                Handle(message: Message): int { 1 }
            }
            """);
        var entry = Entry("config.Register<Fallback>().SpecializeWith<First>()", "import OtherModule");
        var rejected = DSharpCompiler.Compile([entry, new("actors.ds", Actors), actor]);
        Assert.Null(rejected.Startup);
        Assert.Null(rejected.CSharp);
        var diagnostic = Assert.Single(rejected.Diagnostics);
        Assert.Equal(entry.Path, diagnostic.Path);
        Assert.Contains("Ambiguous", diagnostic.Message);

        var qualified = entry with { Text = entry.Text.Replace("SpecializeWith<First>", "SpecializeWith<OtherModule.First>") };
        var accepted = DSharpCompiler.Compile([qualified, new("actors.ds", Actors), actor]);
        Assert.Empty(accepted.Diagnostics);
        Assert.Equal("OtherModule.First", Assert.Single(Assert.IsType<BoundStartupRecipe>(accepted.Startup).Specializations).Actor.Name);
    }

    [Fact]
    public void OrdinarySameNamedMembersRetainNormalResolution()
    {
        var result = DSharpCompiler.Compile("""
            module Ordinary
            import DSharp.Hosting
            type ApplicationConfig { value: int }
            extend ApplicationConfig {
                fn Register(self): ApplicationConfig { self }
                fn SpecializeWith(self): int { self.value }
            }
            fn normal(config: ApplicationConfig): int { config.Register().SpecializeWith() }
            """);
        Assert.Empty(result.Diagnostics);
        Assert.NotNull(result.CSharp);
        Assert.Null(result.Startup);
    }

    private static void CheckLocation(StartupSource location, SourceFile file, string text)
    {
        Assert.Equal(file.Path, location.Path);
        Assert.Equal(text, file.Text.Substring(location.Span.Start, location.Span.Length));
    }

    private static void AssertRejected(SourceFile[] files, string path, string message)
    {
        var result = DSharpCompiler.Compile(files);
        Assert.Null(result.Startup);
        Assert.Null(result.CSharp);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("DS2049", diagnostic.Code);
        Assert.Equal(path, diagnostic.Path);
        Assert.Contains(message, diagnostic.Message);
    }

    private const string Host = """
        using System;
        using DSharp.Generated;

        var recipe = Demo.__DSharp_Startup;
        var provider = new Reader();
        var config = new __DSharp_Hosting.ApplicationConfig();
        Demo.configure(config, provider);
        var declaration = config.GetDeclaration<__DSharp_Interface_0, __DSharp_Record_0, int>();
        Require(ReferenceEquals(declaration.Provider, provider) && ReferenceEquals(declaration.Recipe, recipe));
        Require(recipe.Target == "Business.Fallback" && recipe.Message == "Business.Message" && recipe.ResultType == typeof(int));
        Require(recipe.Specializations.Count == 2 && recipe.Specializations[0].Actor == "Business.Second"
            && recipe.Specializations[1].Actor == "Business.First");
        var first = recipe.Specializations[0];
        var second = recipe.Specializations[1];
        Require(first.ActorType != second.ActorType && first.ActorType != recipe.ActorType && second.ActorType != recipe.ActorType);
        Require(first.ResourceTypes.Count == 1 && first.ResourceTypes[0] == recipe.ResourceType && second.ResourceTypes.Count == 0);
        Require(first.Registration.Path == "startup.ds" && first.Predicate.Path == "actors.ds" && first.Handle.Path == "actors.ds");
        Require(recipe.CreateActor is not null && recipe.InvokeHandle is not null);
        Console.WriteLine("ordered recipe verified");

        static void Require(bool condition) { if (!condition) throw new InvalidOperationException(); }
        sealed class Reader : __DSharp_Hosting.ResourceProvider<__DSharp_Interface_0>, __DSharp_Interface_0
        {
            public int __dsharp_method_read() => throw new InvalidOperationException("Recipe inspection ran an actor.");
        }
        """;
}
