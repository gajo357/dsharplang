using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class SubscriptionHostRegistryTests
{
    [Fact]
    public async Task FreezesGeneratedSubscriptionsWithTheExactHostBindings()
    {
        var compilation = DSharpCompiler.Compile("""
            module Demo
            import DSharp.Hosting

            interface Reader { read(): int }
            type Notice { amount: int }
            actor Audit(reader: Reader) { Handle(message: Notice): int { reader.read() } }
            actor Focus {
                canHandle(message: Notice): bool { message.amount > 10 }
                Handle(message: Notice): int { message.amount }
            }
            actor Index(reader: Reader) { Handle(message: Notice): int { reader.read() } }
            actor Direct(reader: Reader) { Handle(message: Notice): int { reader.read() } }
            fn configure(config: ApplicationConfig, provider: ResourceProvider<Reader>): Unit {
                config.Bind(provider)
                config.Register<Audit>().SpecializeWith<Focus>().SubscribeTo<Notice>(" Notice.Audit ")
                config.Register<Index>().SubscribeTo<Notice>("notice.index")
                config.Register<Direct>()
                ()
            }
            """, "host-subscriptions.ds");
        Assert.Empty(compilation.Diagnostics);
        Assert.NotNull(compilation.CSharp);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Missing runtime assembly: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-host-subscriptions-");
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
            Assert.Contains("frozen subscriptions verified", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    private const string HostProgram = """
        using DSharp.Generated;
        using DSharp.Runtime;
        using Reader = DSharp.Generated.__DSharp_Interface_0;
        using Notice = DSharp.Generated.__DSharp_Record_0;
        using Host = DSharp.Runtime.CheckedApplicationHost<DSharp.Generated.__DSharp_Interface_0>;

        const string auditId = " Notice.Audit ";
        const string indexId = "notice.index";
        var deadline = TimeSpan.FromSeconds(15);
        var schema = new JsonScalarRecordSchema([new("amount", JsonRecordFieldKind.Integer)]);
        var settings = new ConfigurationRegistration(schema, [new("test", null)],
            [new("AMOUNT", "amount", ConfigurationEnvironmentFormat.Json)]);
        var first = new Host();
        var second = new Host();
        var a = new Provider();
        var b = new Provider();
        var startingA = Start(first, a, "41");
        var startingB = Start(second, b, "61");
        await Task.WhenAll(a.Opening.Task, b.Opening.Task).WaitAsync(deadline);
        Require(first.GetSubscription(auditId) is null && second.GetSubscription(indexId) is null);

        b.FinishOpen.SetResult();
        Require(await startingB.WaitAsync(deadline) is null);
        Require(first.GetSubscription(auditId) is null);
        var index = second.GetSubscription(indexId)!;
        Require(index.Declaration.Target == "Demo.Index" && index.Declaration.MessageType == typeof(Notice));
        a.FinishOpen.SetResult();
        Require(await startingA.WaitAsync(deadline) is null);
        var audit = first.GetSubscription(auditId)!;
        Require(audit.Declaration.Id == auditId && audit.Declaration.Target == "Demo.Audit");
        Require(audit.Declaration.MessageType == typeof(Notice) && audit.ContractId == "demo.notice");
        Require(audit.Contract.Matches(index.Contract.Bytes));
        Require(first.GetSubscription("notice.audit") is null && first.GetSubscription("Demo.Direct") is null);
        Require(first.GetSpecializations("Demo.Audit")!.Single().Actor == "Demo.Focus");
        Require(a.Work == 0 && b.Work == 0);

        Require((await first.TryRunRouteAsync<Notice, int>("Demo.Direct", new Notice(0)))!.Result == 41);
        Require((await second.TryRunRouteAsync<Notice, int>("Demo.Direct", new Notice(0)))!.Result == 61);
        Require(a.Work == 2 && b.Work == 2);
        await first.StopAsync().WaitAsync(deadline);
        Require(a.Releases == 1 && b.Releases == 0);
        Require(first.GetSubscription(auditId) is null && second.GetSubscription(auditId) is not null);
        await second.StopAsync().WaitAsync(deadline);
        Require(b.Releases == 1 && second.GetSubscription(indexId) is null);
        Console.WriteLine("frozen subscriptions verified");

        Task<HostStartupFailure?> Start(Host host, Provider provider, string amount) =>
            host.StartRoutesAsync(provider, Describe, settings, "test", [new("AMOUNT", amount)],
                (recipe, value, token) => recipe.Open(value, token, deadline));

        IReadOnlyList<CheckedHostRegistration<Reader>> Describe(Provider provider)
        {
            var config = new __DSharp_Hosting.ApplicationConfig();
            Demo.configure(config, provider);
            var codec = TargetedJsonContract<Notice>.InputRecord("demo.notice", schema,
                notice => { provider.Work++; return [notice.amount]; },
                fields => { provider.Work++; return new Notice((int)fields.ValueAt(0)!); });
            return [Map("Demo.Audit"), Map("Demo.Index"), Map("Demo.Direct")];

            CheckedHostDeclaration<Reader, Notice, int> Map(string target)
            {
                var declaration = config.GetDeclaration<Reader, Notice, int>(target);
                var recipe = declaration.Recipe;
                return new(recipe.Target, recipe.ResourceInterface, declaration.Provider, recipe.RequiresDispatcher,
                    (resource, dispatcher) => { provider.Work++; return recipe.CreateActor(resource, dispatcher); },
                    recipe.InvokeHandle)
                {
                    DefaultActorType = recipe.ActorType,
                    Specializations = recipe.Specializations.Select(item =>
                        new CheckedHostSpecialization(item.Actor, item.ActorType, item.ResourceTypes)
                        {
                            CanHandle = (Func<Notice, bool>)(notice =>
                            {
                                provider.Work++;
                                return ((Func<Notice, bool>)item.CanHandle)(notice);
                            }),
                            CreateActor = item.CreateActor,
                            InvokeHandle = item.InvokeHandle,
                            RequiresDispatcher = item.RequiresDispatcher
                        }).ToArray(),
                    Subscriptions = recipe.Subscriptions.Select(item =>
                        new CheckedHostSubscription(item.Id, item.Target, item.MessageType)).ToArray(),
                    SubscriptionInput = recipe.Subscriptions.Count == 0 ? null : codec
                };
            }
        }

        static void Require(bool condition)
        {
            if (!condition) throw new InvalidOperationException("Host subscription assertion failed.");
        }

        sealed class Provider : __DSharp_Hosting.ResourceProvider<Reader>, Reader
        {
            public readonly TaskCompletionSource Opening = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource FinishOpen = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public int Work;
            public int Releases;
            private int amount;

            public int __dsharp_method_read()
            {
                Work++;
                return amount;
            }

            public async ValueTask<OpenedHostProvider<Reader>> Open(JsonScalarRecord settings, CancellationToken token, TimeSpan deadline)
            {
                amount = (int)settings.ValueAt(0)!;
                Opening.SetResult();
                await FinishOpen.Task.WaitAsync(deadline, token);
                return new(this, () => { Releases++; return ValueTask.CompletedTask; });
            }
        }
        """;
}
