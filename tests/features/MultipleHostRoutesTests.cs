using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class MultipleHostRoutesTests
{
    [Fact]
    public async Task StartsGeneratedRoutesWithDistinctContractsOnTwoHosts()
    {
        var compilation = DSharpCompiler.Compile("""
            module Demo
            import DSharp.Hosting

            interface Reader { read(): int }
            type Request { expected: int }
            actor Read(reader: Reader) { Handle(message: Unit): int { reader.read() } }
            actor Increment(reader: Reader) {
                canHandle(message: Unit): bool { true }
                Handle(message: Unit): int { reader.read() + 1 }
            }
            actor CandidateOnly {
                canHandle(message: Unit): bool { false }
                Handle(message: Unit): int { 0 }
            }
            actor Compare(reader: Reader) {
                Handle(message: Request): string {
                    if reader.read() == message.expected { "match" } else { "different" }
                }
            }
            fn configure(config: ApplicationConfig, provider: ResourceProvider<Reader>): Unit {
                config.Bind(provider)
                config.Register<Read>().SpecializeWith<CandidateOnly>().SpecializeWith<Increment>()
                config.Register<Compare>()
                config.Register<Increment>()
                ()
            }
            """, "host-registry.ds");
        Assert.Empty(compilation.Diagnostics);
        Assert.NotNull(compilation.CSharp);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Missing runtime assembly: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-host-routes-");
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
            Assert.Contains("multiple host routes verified", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    private const string HostProgram = """
        using DSharp.Generated;
        using DSharp.Runtime;
        using Host = DSharp.Runtime.CheckedApplicationHost<DSharp.Generated.__DSharp_Interface_0>;
        using Reader = DSharp.Generated.__DSharp_Interface_0;
        using Request = DSharp.Generated.__DSharp_Record_0;
        using Unit = DSharp.Generated.__DSharp_Unit;

        const string read = "Demo.Read";
        const string compare = "Demo.Compare";
        const string increment = "Demo.Increment";
        const string candidateOnly = "Demo.CandidateOnly";
        var deadline = TimeSpan.FromSeconds(15);
        var schema = new JsonScalarRecordSchema([new("number", JsonRecordFieldKind.Integer)]);
        var settings = new ConfigurationRegistration(schema, [new("test", null)],
            [new("NUMBER", "number", ConfigurationEnvironmentFormat.Json)]);
        var first = new Host();
        var second = new Host();
        var a = new Provider();
        var b = new Provider();
        var startingA = Start(first, a, "42");
        var startingB = Start(second, b, "61");
        await Task.WhenAll(a.OpenEntered.Task, b.OpenEntered.Task).WaitAsync(deadline);
        Require(!first.IsReady && !second.IsReady, "early readiness");
        Require(first.GetSpecializations(read) is null && second.GetSpecializations(compare) is null, "early registry");
        Require(await first.TryRunRouteAsync<Unit, int>(increment, default) is null, "early attempt");
        Require(first.SelectRoute<Unit, int>(read, default).Status == CheckedSelectionStatus.Unavailable, "early selection");

        b.FinishOpen.SetResult();
        Require(await startingB.WaitAsync(deadline) is null && second.IsReady, "second startup failed");
        Require(!first.IsReady && first.GetSpecializations(increment) is null, "shared readiness");
        a.FinishOpen.SetResult();
        Require(await startingA.WaitAsync(deadline) is null && first.IsReady, "first startup failed");
        Require(a.Opens == 1 && b.Opens == 1 && a.Reads == 0 && b.Reads == 0, "startup ran actor work");

        var candidates = first.GetSpecializations(read)!;
        Require(candidates.Select(item => item.Actor).SequenceEqual([candidateOnly, increment]), "candidate order");
        Require(first.GetSpecializations(candidateOnly) is null && first.GetSpecializations(increment)!.Count == 0, "explicit registration");
        var selection = first.SelectRoute<Unit, int>(read, default);
        var direct = first.SelectRoute<Unit, int>(increment, default);
        Require(selection is { Status: CheckedSelectionStatus.Selected, RequestedTarget: read, SelectedActor: increment } &&
            direct is { Status: CheckedSelectionStatus.Selected, RequestedTarget: increment, SelectedActor: increment } &&
            selection.ActorType == direct.ActorType, "independent candidate target");
        Require(first.SelectRoute<Unit, string>(compare, default).Status == CheckedSelectionStatus.Unavailable &&
            first.SelectRoute<Request, int>(compare, new Request(42)).Status == CheckedSelectionStatus.Unavailable, "wrong CLR contract");
        Require(first.SelectRoute<Unit, int>(candidateOnly, default).Status == CheckedSelectionStatus.Unavailable, "implicit candidate target");
        Require(await first.TryRunRouteAsync<Unit, int>(read, default) is null, "unsafe default-only attempt");
        Require(await first.TryRunRouteAsync<Unit, int>("demo.Increment", default) is null, "case-insensitive target");

        Require((await first.TryRunRouteAsync<Unit, int>(increment, default))!.Result == 43 &&
            (await second.TryRunRouteAsync<Unit, int>(increment, default))!.Result == 62, "wrong host provider");
        Require((await first.TryRunRouteAsync<Request, string>(compare, new Request(42)))!.Result == "match" &&
            (await second.TryRunRouteAsync<Request, string>(compare, new Request(42)))!.Result == "different", "wrong route contract");
        Require(a.Reads == 2 && b.Reads == 2, "incorrect attempt count");
        await first.StopAsync().WaitAsync(deadline);
        Require(a.Releases == 1 && b.Releases == 0 && !first.IsReady && second.IsReady, "shared shutdown");
        Require(await first.TryRunRouteAsync<Request, string>(compare, new Request(42)) is null, "admission after shutdown");
        await second.StopAsync().WaitAsync(deadline);
        Require(b.Releases == 1, "provider release count");
        Console.WriteLine("multiple host routes verified");

        Task<HostStartupFailure?> Start(Host host, Provider provider, string number) => host.StartRoutesAsync(provider,
            Describe, settings, "test", [new("NUMBER", number)], static (recipe, snapshot, token) => recipe.Open(snapshot, token));

        static IReadOnlyList<CheckedHostRegistration<Reader>> Describe(Provider provider)
        {
            var config = new __DSharp_Hosting.ApplicationConfig();
            Demo.configure(config, provider);
            return [ToRoute(config.GetDeclaration<Reader, Unit, int>(read)),
                ToRoute(config.GetDeclaration<Reader, Request, string>(compare)),
                ToRoute(config.GetDeclaration<Reader, Unit, int>(increment))];
        }

        static CheckedHostDeclaration<Reader, TMessage, TResult> ToRoute<TMessage, TResult>(
            __DSharp_Hosting.Declaration<Reader, TMessage, TResult> declaration)
        {
            var recipe = declaration.Recipe;
            return new(recipe.Target, recipe.ResourceInterface, declaration.Provider, recipe.RequiresDispatcher, recipe.CreateActor, recipe.InvokeHandle)
            {
                DefaultActorType = recipe.ActorType,
                Specializations = recipe.Specializations.Select(item => new CheckedHostSpecialization(item.Actor, item.ActorType, item.ResourceTypes)
                {
                    CanHandle = item.CanHandle,
                    RequiresDispatcher = item.RequiresDispatcher,
                    CreateActor = item.CreateActor,
                    InvokeHandle = item.InvokeHandle
                }).ToArray()
            };
        }

        static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

        sealed class Provider : __DSharp_Hosting.ResourceProvider<Reader>
        {
            internal readonly TaskCompletionSource OpenEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal readonly TaskCompletionSource FinishOpen = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal int Opens;
            internal int Reads;
            internal int Releases;

            internal async ValueTask<OpenedHostProvider<Reader>> Open(JsonScalarRecord snapshot, CancellationToken token)
            {
                Opens++;
                var reader = new LiveReader(this, (int)snapshot.ValueAt(0)!);
                OpenEntered.SetResult();
                await FinishOpen.Task.WaitAsync(token);
                return new(reader, () => { Releases++; return ValueTask.CompletedTask; });
            }

            private sealed class LiveReader(Provider owner, int setting) : Reader
            {
                public int __dsharp_method_read() { owner.Reads++; return setting; }
            }
        }
        """;
}
