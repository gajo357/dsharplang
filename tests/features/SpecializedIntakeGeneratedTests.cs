using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class SpecializedIntakeGeneratedTests
{
    [Fact]
    public async Task GeneratedDispatchSelectsWithTheFrozenRecipeAndUsesExplicitIdentities()
    {
        var compilation = DSharpCompiler.Compile("""
            module Demo
            import DSharp.Hosting
            interface Reader { read(): int }
            type Request { amount: int }
            actor Fallback(reader: Reader) { Handle(message: Request): int { reader.read() } }
            actor First {
                canHandle(message: Request): bool { message.amount > 10 }
                Handle(message: Request): int { 1 }
            }
            actor Second {
                canHandle(message: Request): bool { message.amount > 0 }
                Handle(message: Request): int { 2 }
            }
            fn configure(config: ApplicationConfig, provider: ResourceProvider<Reader>): Unit {
                config.Bind(provider)
                config.Register<Fallback>().SpecializeWith<First>().SpecializeWith<Second>()
                ()
            }
            async fn submit(message: Request) { await Dispatch<Fallback>(message) }
            """, "specialized-intake.ds");
        Assert.Empty(compilation.Diagnostics);
        Assert.NotNull(compilation.CSharp);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Missing runtime assembly: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-specialized-intake-");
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
            Assert.Contains("specialized intake verified", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    private const string HostProgram = """
        using DSharp.Generated;
        using DSharp.Runtime;
        using Reader = DSharp.Generated.__DSharp_Interface_0;
        using Request = DSharp.Generated.__DSharp_Record_0;

        var recipe = Demo.__DSharp_Startup;
        var identities = new Dictionary<Type, string>
        {
            [recipe.Specializations[0].ActorType] = "implementation-a",
            [recipe.Specializations[1].ActorType] = "implementation-b"
        };
        var route = new TargetedIntakeRoute<Request, int>(recipe.Target, "target-id", "implementation-default",
            TargetedJsonContract<Request>.Record("request-v1", new([new("amount", JsonRecordFieldKind.Integer)]),
                value => [value.amount]), TargetedJsonContract<int>.Scalar("result-v1"));
        var store = new Intake();
        var dispatcher = new CheckedTargetedDispatcher<Request, int>("application", route, store, identities);
        var provider = new Provider();
        var host = new CheckedApplicationHost<Reader, Request, int>();
        var settings = new ConfigurationRegistration(new([]), [new("default", null)], [], defaults: "{}"u8.ToArray());
        var failure = await host.StartAsync(provider, supplied =>
        {
            var config = new __DSharp_Hosting.ApplicationConfig();
            Demo.configure(config, supplied);
            var generated = config.GetDeclaration<Reader, Request, int>();
            var registered = generated.Recipe;
            return new(registered.Target, registered.ResourceInterface, generated.Provider, registered.RequiresDispatcher,
                registered.CreateActor, registered.InvokeHandle)
            {
                DefaultActorType = registered.ActorType,
                Specializations = registered.Specializations.Select(candidate => new CheckedHostSpecialization(
                    candidate.Actor, candidate.ActorType, candidate.ResourceTypes) { CanHandle = candidate.CanHandle }).ToArray()
            };
        }, settings, "default", [], (supplied, _, _) =>
            ValueTask.FromResult(new OpenedHostProvider<Reader>(supplied, static () => ValueTask.CompletedTask)), dispatcher: dispatcher);
        Require(failure is null && host.IsReady, $"startup: {failure}");
        foreach (var (value, expected) in new[] { (14, "implementation-a"), (2, "implementation-b"), (0, "implementation-default") })
        {
            var receipt = await Demo.submit(dispatcher.ForSubmission($"operation-{value}", route), new Request(value));
            Require(receipt.InvocationId is Guid invocation && store.Accepted.TryGetValue(invocation, out var submission) &&
                submission == ("target-id", expected, $"{{\"amount\":{value}}}"), "wrong durable request");
        }
        Require(store.Accepted.Count == 3, "wrong number of submissions");
        Require(provider.Reads == 0, "admission executed Handle");
        await host.StopAsync();
        Console.WriteLine("specialized intake verified");

        static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

        sealed class Provider : __DSharp_Hosting.ResourceProvider<Reader>, Reader
        {
            internal int Reads;
            public int __dsharp_method_read() => ++Reads;
        }

        sealed class Intake : ITargetedIntakeStore
        {
            internal Dictionary<Guid, (string Target, string? Selected, string Payload)> Accepted { get; } = [];
            public TimeSpan RetentionHorizon => TimeSpan.FromDays(1);
            public void ValidateReady(string applicationId) { }
            public Guid Accept(TargetedRequest request, Func<string?> selectImplementation, TargetedParentFence? parent)
            {
                if (parent is not null || request.Operation != TargetedOperation.Dispatch)
                    throw new InvalidOperationException("expected detached targeted dispatch");
                var id = Guid.NewGuid();
                Accepted.Add(id, (request.RequestedTarget, selectImplementation(), System.Text.Encoding.UTF8.GetString(request.Payload)));
                return id;
            }
        }
        """;
}
