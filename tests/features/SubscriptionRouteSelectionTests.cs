using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class SubscriptionRouteSelectionTests
{
    [Fact]
    public async Task EvaluatesGeneratedCandidatesForEachSubscriptionOnItsOwnHost()
    {
        var compilation = DSharpCompiler.Compile("""
            module Demo
            import DSharp.Hosting

            interface Reader { read(): int }
            type Notice { amount: int }
            actor Audit(reader: Reader) { Handle(message: Notice): int { reader.read() } }
            actor Large {
                canHandle(message: Notice): bool { message.amount > 10 }
                Handle(message: Notice): int { message.amount }
            }
            actor Positive {
                canHandle(message: Notice): bool { message.amount > 0 }
                Handle(message: Notice): int { message.amount }
            }
            fn configure(config: ApplicationConfig, provider: ResourceProvider<Reader>): Unit {
                config.Bind(provider)
                config.Register<Audit>().SpecializeWith<Large>().SpecializeWith<Positive>()
                    .SubscribeTo<Notice>("audit.a").SubscribeTo<Notice>("audit.b")
                ()
            }
            """, "subscription-selection.ds");
        Assert.Empty(compilation.Diagnostics);
        Assert.NotNull(compilation.CSharp);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Missing runtime assembly: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-subscription-selection-");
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

            using var process = Process.Start(new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = directory.FullName, RedirectStandardOutput = true, RedirectStandardError = true,
                ArgumentList = { "run", "--project", "Host.csproj", "--configuration", "Release" }
            })!;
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
            Assert.Contains("subscription selection verified", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    private const string HostProgram = """
        using DSharp.Generated;
        using DSharp.Runtime;
        using Reader = DSharp.Generated.__DSharp_Interface_0;
        using Notice = DSharp.Generated.__DSharp_Record_0;
        using Host = DSharp.Runtime.CheckedApplicationHost<DSharp.Generated.__DSharp_Interface_0>;

        const string target = "Demo.Audit";
        var schema = new JsonScalarRecordSchema([new("amount", JsonRecordFieldKind.Integer)]);
        var settings = new ConfigurationRegistration(schema, [new("test", null)], [], defaults: "{\"amount\":0}"u8.ToArray());
        var codec = TargetedJsonContract<Notice>.InputRecord("demo.notice", schema,
            _ => throw new InvalidOperationException(), _ => throw new InvalidOperationException());
        var first = new Host();
        var second = new Host();
        var a = new Provider();
        var b = new Provider();
        Require(await Start(first, a, reverse: false) is null);
        Require(await Start(second, b, reverse: true) is null);
        Require(a.Visits.Count == 0 && b.Visits.Count == 0);

        Check(first.SelectSubscriptions(new Notice(20)), "Demo.Large");
        Require(a.Visits.SequenceEqual(new[] { "Demo.Large", "Demo.Large" }));
        Check(second.SelectSubscriptions(new Notice(20)), "Demo.Positive");
        Require(b.Visits.SequenceEqual(new[] { "Demo.Positive", "Demo.Positive" }));
        a.Visits.Clear();
        Check(first.SelectSubscriptions(new Notice(0)), target);
        Require(a.Visits.SequenceEqual(new[] { "Demo.Large", "Demo.Positive", "Demo.Large", "Demo.Positive" }));

        await first.StopAsync();
        Require(first.SelectSubscriptions(new Notice(20)).Status == CheckedSelectionStatus.Unavailable);
        Check(second.SelectSubscriptions(new Notice(20)), "Demo.Positive");
        await second.StopAsync();
        Console.WriteLine("subscription selection verified");

        Task<HostStartupFailure?> Start(Host host, Provider provider, bool reverse) =>
            host.StartRoutesAsync(provider, supplied =>
            {
                var config = new __DSharp_Hosting.ApplicationConfig();
                Demo.configure(config, supplied);
                var declaration = config.GetDeclaration<Reader, Notice, int>(target);
                var recipe = declaration.Recipe;
                var candidates = recipe.Specializations.Select(candidate => new CheckedHostSpecialization(
                    candidate.Actor, candidate.ActorType, candidate.ResourceTypes)
                {
                    CanHandle = (Func<Notice, bool>)(message =>
                    {
                        supplied.Visits.Add(candidate.Actor);
                        return ((Func<Notice, bool>)candidate.CanHandle)(message);
                    })
                });
                if (reverse) candidates = candidates.Reverse();
                return [new CheckedHostDeclaration<Reader, Notice, int>(recipe.Target, recipe.ResourceInterface,
                    declaration.Provider, recipe.RequiresDispatcher, (_, _) => throw new InvalidOperationException(),
                    recipe.InvokeHandle)
                {
                    DefaultActorType = recipe.ActorType,
                    Specializations = candidates.ToArray(),
                    Subscriptions = recipe.Subscriptions.Select(item =>
                        new CheckedHostSubscription(item.Id, item.Target, item.MessageType)).ToArray(),
                    SubscriptionInput = codec
                }];
            }, settings, "test", [], static (supplied, _, _) => ValueTask.FromResult(
                new OpenedHostProvider<Reader>(supplied, static () => ValueTask.CompletedTask)));

        void Check(CheckedSubscriptionSelection selection, string expected)
        {
            Require(selection.Status == CheckedSelectionStatus.Selected && selection.FailedSubscriptionId is null);
            Require(selection.Selections.Select(item => item.Subscription.Declaration.Id).Order()
                .SequenceEqual(new[] { "audit.a", "audit.b" }));
            foreach (var item in selection.Selections)
            {
                Require(item.Route.RequestedTarget == target && item.Route.SelectedActor == expected);
                Require(item.Route.MessageType == typeof(Notice) && item.Route.ResultType == typeof(int));
                Require(item.Subscription.ContractId == codec.Id);
            }
        }

        static void Require(bool condition)
        {
            if (!condition) throw new InvalidOperationException("Subscription selection assertion failed.");
        }

        sealed class Provider : __DSharp_Hosting.ResourceProvider<Reader>, Reader
        {
            internal readonly List<string> Visits = [];
            public int __dsharp_method_read() => throw new InvalidOperationException();
        }
        """;
}
