using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class SpecializationSelectionTests
{
    private static string Source(string predicate) => $$"""
        module Demo
        import DSharp.Hosting
        interface Reader { read(): int }
        type Request { number: int
                       enabled: bool }
        fn helper(message: Request): bool { message.enabled }
        actor Fallback(reader: Reader) { Handle(message: Request): int { reader.read() } }
        actor First(reader: Reader) {
            canHandle(message: Request): bool { {{predicate}} }
            Handle(message: Request): int { reader.read() }
        }
        actor Second {
            canHandle(message: Request): bool { message.number > 1 || false }
            Handle(message: Request): int { 2 }
        }
        fn configure(config: ApplicationConfig, provider: ResourceProvider<Reader>): Unit {
            config.Bind(provider)
            config.Register<Fallback>().SpecializeWith<First>().SpecializeWith<Second>()
            ()
        }
        """;

    [Theory]
    [InlineData("reader.read() > 0")]
    [InlineData("helper(message)")]
    [InlineData("message == message")]
    [InlineData("message.number + 1 > 2")]
    [InlineData("let values = MutableList<int>()\n            values.add(1)\n            true")]
    public void RejectsUnprovenPredicateOperationsAtTheDeclaration(string predicate)
    {
        var source = Source(predicate);
        var result = DSharpCompiler.Compile(source, "predicate.ds");
        Assert.Null(result.CSharp);
        Assert.Null(result.Startup);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("DS2049", diagnostic.Code);
        Assert.Equal("predicate.ds", diagnostic.Path);
        Assert.Equal("canHandle", source.Substring(diagnostic.Span.Start, diagnostic.Span.Length));
        Assert.Contains("canHandle must be pure", diagnostic.Message);
    }

    [Fact]
    public void RejectsDispatchInASynchronousPredicate()
    {
        var result = DSharpCompiler.Compile(Source("let sent = Dispatch<Fallback>(message)\n            true"), "predicate.ds");
        Assert.Null(result.CSharp);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("DS2048", diagnostic.Code);
        Assert.Equal("predicate.ds", diagnostic.Path);
    }

    [Fact]
    public async Task GeneratedPredicatesSelectFromReadyHostLocalRoutes()
    {
        var result = DSharpCompiler.Compile(Source("message.enabled && !(message.number <= -1)"), "predicate.ds");
        Assert.Empty(result.Diagnostics);
        Assert.NotNull(result.CSharp);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Missing runtime assembly: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-selection-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), result.CSharp);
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
            Assert.Contains("checked selection verified", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    private const string HostProgram = """
        using DSharp.Generated;
        using DSharp.Runtime;
        using Host = DSharp.Runtime.CheckedApplicationHost<DSharp.Generated.__DSharp_Interface_0, DSharp.Generated.__DSharp_Record_0, int>;
        using Reader = DSharp.Generated.__DSharp_Interface_0;
        using Request = DSharp.Generated.__DSharp_Record_0;

        const string target = "Demo.Fallback";
        var recipe = Demo.__DSharp_Startup;
        var a = new Host();
        var b = new Host();
        var bothMatch = new Request(3, true);
        var neitherMatches = new Request(0, false);
        var firstOnly = new Request(0, true);
        var firstProvider = new Provider();
        var secondProvider = new Provider();
        var firstStart = Start(a, firstProvider, reverse: false);
        var secondStart = Start(b, secondProvider, reverse: true);
        Require(a.Select(target, bothMatch).Status == CheckedSelectionStatus.Unavailable, "select before readiness");
        Require(b.Select(target, bothMatch).Status == CheckedSelectionStatus.Unavailable, "select before readiness");
        firstProvider.AllowOpen.SetResult();
        secondProvider.AllowOpen.SetResult();
        var results = await Task.WhenAll(firstStart, secondStart).WaitAsync(TimeSpan.FromSeconds(15));
        Require(results.All(result => result is null), "host failed to start");
        Require(recipe.Specializations[0].Actor == "Demo.First" && recipe.Specializations[1].Actor == "Demo.Second", "emitted chain order");

        Check(a.Select(target, bothMatch), "Demo.First", recipe.Specializations[0].ActorType);
        Check(b.Select(target, bothMatch), "Demo.Second", recipe.Specializations[1].ActorType);
        Check(b.Select(target, firstOnly), "Demo.First", recipe.Specializations[0].ActorType);
        Check(a.Select(target, neitherMatches), target, recipe.ActorType);
        Check(b.Select(target, neitherMatches), target, recipe.ActorType);
        Require(a.Select("Demo.First", bothMatch).Status == CheckedSelectionStatus.Unavailable, "candidate is a route");
        Require(await a.TryRunAsync(target, bothMatch) is null, "selection entered the default-only executor");
        Require(firstProvider.Reads == 0 && secondProvider.Reads == 0, "selection ran a Handle");
        await a.StopAsync();
        Require(a.Select(target, bothMatch).Status == CheckedSelectionStatus.Unavailable, "select after shutdown");
        Check(b.Select(target, bothMatch), "Demo.Second", recipe.Specializations[1].ActorType);
        await b.StopAsync();
        Console.WriteLine("checked selection verified");

        static Task<HostStartupFailure?> Start(Host host, Provider provider, bool reverse)
        {
            var settings = new ConfigurationRegistration(new JsonScalarRecordSchema([new("number", JsonRecordFieldKind.Integer)]),
                [new("test", null)], [], defaults: "{\"number\":42}"u8.ToArray());
            return host.StartAsync(provider, supplied =>
            {
                var config = new __DSharp_Hosting.ApplicationConfig();
                Demo.configure(config, supplied);
                var declaration = config.GetDeclaration<Reader, Request, int>();
                var recipe = declaration.Recipe;
                var candidates = recipe.Specializations.Select(candidate => new CheckedHostSpecialization(
                    candidate.Actor, candidate.ActorType, candidate.ResourceTypes) { CanHandle = candidate.CanHandle });
                if (reverse) candidates = candidates.Reverse();
                return new(recipe.Target, recipe.ResourceInterface, declaration.Provider,
                    recipe.RequiresDispatcher, recipe.CreateActor, recipe.InvokeHandle)
                    { DefaultActorType = recipe.ActorType, Specializations = candidates.ToArray() };
            }, settings, "test", [], static async (supplied, _, token) =>
            {
                await supplied.AllowOpen.Task.WaitAsync(token);
                return new(supplied, static () => ValueTask.CompletedTask);
            });
        }

        static void Check(CheckedSelection selection, string selected, Type actorType) => Require(
            selection == new CheckedSelection(CheckedSelectionStatus.Selected, target, selected, actorType, typeof(Request), typeof(int)),
            $"unexpected decision {selection}");

        static void Require(bool condition, string error) { if (!condition) throw new InvalidOperationException(error); }

        sealed class Provider : __DSharp_Hosting.ResourceProvider<Reader>, Reader
        {
            internal readonly TaskCompletionSource AllowOpen = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal int Reads;
            public int __dsharp_method_read() => ++Reads;
        }
        """;
}
