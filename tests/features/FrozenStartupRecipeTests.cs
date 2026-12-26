using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class FrozenStartupRecipeTests
{
    [Fact]
    public async Task FreezesGeneratedCandidatesPerHost()
    {
        var compilation = DSharpCompiler.Compile("""
            module Demo
            import DSharp.Hosting
            interface Reader { read(): int }
            actor Worker(reader: Reader) { Handle(message: Unit): int { reader.read() } }
            actor WithReader(reader: Reader) {
                canHandle(message: Unit): bool { reader.read() > 0 }
                Handle(message: Unit): int { reader.read() }
            }
            actor WithoutReader {
                canHandle(message: Unit): bool { true }
                Handle(message: Unit): int { 99 }
            }
            fn configure(config: ApplicationConfig, provider: ResourceProvider<Reader>): Unit {
                config.Bind(provider)
                config.Register<Worker>().SpecializeWith<WithoutReader>().SpecializeWith<WithReader>()
                ()
            }
            """, "frozen-host.ds");
        Assert.Empty(compilation.Diagnostics);
        Assert.NotNull(compilation.CSharp);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Missing runtime assembly: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-frozen-");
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
            Assert.Contains("frozen startup verified", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    private const string HostProgram = """
        using DSharp.Generated;
        using DSharp.Runtime;
        using Host = DSharp.Runtime.CheckedApplicationHost<DSharp.Generated.__DSharp_Interface_0, DSharp.Generated.__DSharp_Unit, int>;
        using Declaration = DSharp.Runtime.CheckedHostDeclaration<DSharp.Generated.__DSharp_Interface_0, DSharp.Generated.__DSharp_Unit, int>;
        using Reader = DSharp.Generated.__DSharp_Interface_0;
        using Unit = DSharp.Generated.__DSharp_Unit;

        const string target = "Demo.Worker";
        const string firstCandidate = "Demo.WithoutReader";
        const string secondCandidate = "Demo.WithReader";
        var deadline = TimeSpan.FromSeconds(15);
        var schema = new JsonScalarRecordSchema([new("number", JsonRecordFieldKind.Integer)]);
        var settings = new ConfigurationRegistration(schema, [new("test", null)], [new("NUMBER", "number", ConfigurationEnvironmentFormat.Json)]);
        var first = new Host();
        var second = new Host();
        var a = new Provider();
        var b = new Provider();
        var startingA = Start(first, a, "42");
        var startingB = Start(second, b, "61");
        await Task.WhenAll(a.OpenEntered.Task, b.OpenEntered.Task).WaitAsync(deadline);
        Require(first.GetSpecializations(target) is null && second.GetSpecializations(target) is null, "early registry");
        Require(!first.IsReady && !second.IsReady, "early readiness");

        b.CompleteOpen.SetResult();
        Require(await startingB.WaitAsync(deadline) is null && second.IsReady, "second startup failed");
        Require(first.GetSpecializations(target) is null && !first.IsReady, "shared readiness");
        a.CompleteOpen.SetResult();
        Require(await startingA.WaitAsync(deadline) is null && first.IsReady, "first startup failed");
        Require(a.Setting == 42 && b.Setting == 61 && !ReferenceEquals(a.Instance, b.Instance), "shared provider binding");

        var candidatesA = first.GetSpecializations(target)!;
        var candidatesB = second.GetSpecializations(target)!;
        Require(!ReferenceEquals(candidatesA, candidatesB), "shared candidate registry");
        foreach (var candidates in new[] { candidatesA, candidatesB })
        {
            Require(candidates.Select(item => item.Actor).SequenceEqual([firstCandidate, secondCandidate]), "candidate order");
            Require(candidates[0].ResourceTypes.Count == 0 && candidates[1].ResourceTypes.SequenceEqual([typeof(Reader)]), "candidate interface binding");
            Require(candidates[0].ActorType != candidates[1].ActorType, "candidate CLR identity");
        }
        Require(first.GetSpecializations(firstCandidate) is null && second.GetSpecializations(secondCandidate) is null, "candidate is a standalone target");
        Require(await first.TryRunAsync(target, default) is null && await second.TryRunAsync(secondCandidate, default) is null, "default-only path admitted a specialized route");
        Require(a.Reads == 0 && b.Reads == 0, "startup ran a predicate or Handle");
        await first.StopAsync().WaitAsync(deadline);
        Require(first.GetSpecializations(target) is null && !first.IsReady && second.IsReady, "shared shutdown");
        Require(a.Releases == 1 && b.Releases == 0, "shared provider ownership");
        await second.StopAsync().WaitAsync(deadline);
        Require(a.Releases == 1 && b.Releases == 1, "provider release count");
        Console.WriteLine("frozen startup verified");

        Task<HostStartupFailure?> Start(Host host, Provider provider, string number) => host.StartAsync(provider,
            Describe, settings, "test", [new("NUMBER", number)], static (recipe, snapshot, token) => recipe.Open(snapshot, token));

        static Declaration Describe(Provider provider)
        {
            var config = new __DSharp_Hosting.ApplicationConfig();
            Demo.configure(config, provider);
            var declaration = config.GetDeclaration<Reader, Unit, int>();
            var recipe = declaration.Recipe;
            return new(recipe.Target, recipe.ResourceInterface, declaration.Provider, recipe.RequiresDispatcher, recipe.CreateActor, recipe.InvokeHandle)
            {
                DefaultActorType = recipe.ActorType,
                Specializations = recipe.Specializations.Select(item => new CheckedHostSpecialization(item.Actor, item.ActorType, item.ResourceTypes)).ToArray()
            };
        }

        static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

        sealed class Provider : __DSharp_Hosting.ResourceProvider<Reader>
        {
            internal readonly TaskCompletionSource OpenEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal readonly TaskCompletionSource CompleteOpen = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal Reader? Instance;
            internal int Setting;
            internal int Reads;
            internal int Releases;

            internal async ValueTask<OpenedHostProvider<Reader>> Open(JsonScalarRecord snapshot, CancellationToken token)
            {
                Setting = (int)snapshot.ValueAt(0)!;
                var instance = new LiveReader(this);
                Instance = instance;
                OpenEntered.SetResult();
                await CompleteOpen.Task.WaitAsync(token);
                return new(instance, () => { Releases++; return ValueTask.CompletedTask; });
            }

            private sealed class LiveReader(Provider owner) : Reader
            {
                public int __dsharp_method_read() { owner.Reads++; return owner.Setting; }
            }
        }
        """;
}
