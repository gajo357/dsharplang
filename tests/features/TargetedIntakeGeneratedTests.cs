using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class TargetedIntakeGeneratedTests
{
    [Fact]
    public async Task SubmitsGeneratedDispatchThroughCheckedHost()
    {
        var compilation = DSharpCompiler.Compile("""
            module Demo
            import DSharp.Hosting
            interface Reader { async read(): int }
            actor Worker(reader: Reader) {
                Handle(message: Unit): Unit {
                    let ignored = await reader.read()
                    ()
                }
            }
            fn configure(config: ApplicationConfig, reader: ResourceProvider<Reader>): Unit {
                config.Bind(reader)
                config.Register<Worker>()
                ()
            }
            async fn submit() { await Dispatch<Worker>(()) }
            """, "targeted-intake.ds");
        Assert.Empty(compilation.Diagnostics);
        Assert.NotNull(compilation.Startup);
        Assert.NotNull(compilation.CSharp);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Missing runtime assembly: {runtime}");

        var directory = Directory.CreateTempSubdirectory("ds-targeted-intake-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compilation.CSharp);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"), HostProgram);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Host.csproj"), $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType><AssemblyName>DSR</AssemblyName><TargetFramework>net11.0</TargetFramework>
                    <ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors>
                  </PropertyGroup>
                  <ItemGroup><Reference Include="DSharp.Runtime"><HintPath>{SecurityElement.Escape(runtime)}</HintPath></Reference></ItemGroup>
                </Project>
                """);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "global.json"),
                """{"sdk":{"version":"11.0.100","rollForward":"disable"}}""");
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "NuGet.Config"),
                "<configuration><packageSources><clear/></packageSources></configuration>");
            await Run(directory.FullName, "build", "Host.csproj", "-c", "Release", "--nologo");
            Assert.Contains("generated dispatch verified", await Run(directory.FullName, Path.Combine(directory.FullName, "bin/Release/net11.0/DSR.dll")));
        }
        finally { directory.Delete(recursive: true); }
    }

    private static async Task<string> Run(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException($"Generated host {arguments[0]} timed out.");
        }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, output);
        return output;
    }

    private const string HostProgram = """
        using DSharp.Generated;
        using DSharp.Runtime;
        using Reader = DSharp.Generated.__DSharp_Interface_0;
        using Unit = DSharp.Generated.__DSharp_Unit;

        var store = new Intake();
        var registration = new TargetedIntakeRoute<Unit, Unit>("Demo.Worker", "worker-id", "default-id",
            TargetedJsonContract<Unit>.Unit("worker-input-v1"), TargetedJsonContract<Unit>.Unit("worker-result-v1"));
        var router = new CheckedTargetedDispatcher<Unit, Unit>("application", registration, store);
        var caller = router.ForSubmission("operation", registration);
        var host = new CheckedApplicationHost<Reader, Unit, Unit>();
        var provider = new Provider();
        var settings = new ConfigurationRegistration(new([]), [new("default", null)], [], defaults: "{}"u8.ToArray());
        try { await Demo.submit(caller); throw new Exception("Submission was admitted before startup."); }
        catch (TargetedIntakeException rejected) when (rejected.Problem == TargetedIntakeProblem.HostUnavailable) { }
        var started = await host.StartAsync(provider, supplied =>
        {
            var config = new __DSharp_Hosting.ApplicationConfig();
            Demo.configure(config, supplied);
            var declaration = config.GetDeclaration<Reader, Unit, Unit>();
            var recipe = declaration.Recipe;
            return new(recipe.Target, recipe.ResourceInterface, declaration.Provider, recipe.RequiresDispatcher, recipe.CreateActor, recipe.InvokeHandle);
        }, settings, "default", [], (_, _, _) => ValueTask.FromResult(new OpenedHostProvider<Reader>(provider, () => ValueTask.CompletedTask)), dispatcher: router);
        if (started is not null || !host.IsReady) throw new Exception($"Startup failed: {started}");
        var receipt = await Demo.submit(caller);
        if (receipt.InvocationId != store.Invocation || store.Count != 1) throw new Exception("Generated receipt did not correspond to admission.");
        await host.StopAsync();
        try { await Demo.submit(caller); throw new Exception("Submission was admitted after shutdown."); }
        catch (TargetedIntakeException rejected) when (rejected.Problem == TargetedIntakeProblem.HostUnavailable) { }
        Console.WriteLine("generated dispatch verified");

        sealed class Provider : __DSharp_Hosting.ResourceProvider<Reader>, Reader
        {
            public Task<int> __dsharp_method_read() => throw new Exception("Submission executed Handle.");
        }

        sealed class Intake : ITargetedIntakeStore
        {
            internal readonly Guid Invocation = Guid.NewGuid();
            internal int Count;
            public TimeSpan RetentionHorizon => TimeSpan.FromDays(1);
            public void ValidateReady(string applicationId)
            {
                if (applicationId != "application") throw new Exception("Wrong application binding.");
            }
            public Guid Accept(TargetedRequest request, Func<string?> selectDefault, TargetedParentFence? parent)
            {
                Count++;
                if (request.ApplicationId != "application" || request.SubmissionId != "operation" || request.RequestedTarget != "worker-id" ||
                    selectDefault() != "default-id" || !request.Payload.AsSpan().SequenceEqual("{}"u8) || parent is not null ||
                    request.Operation != TargetedOperation.Dispatch) throw new Exception("Unexpected generated submission.");
                return Invocation;
            }
        }
        """;
}
