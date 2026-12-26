using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ConfigAdmissionTests
{
    [Fact]
    public async Task CheckedHostRequiresValidSettingsBeforeDispatch()
    {
        var compilation = DSharpCompiler.Compile("""
            module Demo
            import DSharp.Hosting

            interface Reader { read(): int }
            actor Worker(reader: Reader) { Handle(message: Unit): int { reader.read() } }

            fn configure(config: ApplicationConfig, reader: ResourceProvider<Reader>): Unit {
                config.Bind(reader)
                config.Register<Worker>()
                ()
            }
            async fn submit() { await Dispatch<Worker>(()) }
            """, "config-admission.ds");
        Assert.Empty(compilation.Diagnostics);
        Assert.NotNull(compilation.Startup);
        Assert.NotNull(compilation.CSharp);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Missing runtime assembly: {runtime}");

        var directory = Directory.CreateTempSubdirectory("ds-config-admission-");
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
            Assert.Contains("configuration admission verified", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    private const string HostProgram = """"
        using DSharp.Generated;
        using DSharp.Runtime;
        using Host = DSharp.Runtime.CheckedApplicationHost<DSharp.Generated.__DSharp_Interface_0, DSharp.Generated.__DSharp_Unit, int>;
        using Reader = DSharp.Generated.__DSharp_Interface_0;
        using Unit = DSharp.Generated.__DSharp_Unit;

        const string app = "config-test";
        const string submission = "worker-call";
        const string key = "PRIVATE_OVERRIDE_KEY";
        const string unknown = "PRIVATE_UNAPPROVED_KEY";
        var wait = TimeSpan.FromSeconds(15);
        var basePath = Write("base.json", """{"baseValue":2,"profileValue":8,"overrideValue":8}""");
        var validPath = Write("profile.json", """{"profileValue":3,"overrideValue":9}""");
        var badPath = Write("private-profile.json", """{"profileValue":"private-file-value"}""");
        var schema = new JsonScalarRecordSchema([
            new("defaultValue", JsonRecordFieldKind.Integer),
            new("baseValue", JsonRecordFieldKind.Integer),
            new("profileValue", JsonRecordFieldKind.Integer),
            new("overrideValue", JsonRecordFieldKind.Integer)]);
        var settings = new ConfigurationRegistration(schema,
            [new("valid", new(validPath, true)), new("bad", new(badPath, true)), new("missing", null)],
            [new(key, "overrideValue", ConfigurationEnvironmentFormat.Json)], new(basePath, true),
            """{"defaultValue":1,"baseValue":7,"overrideValue":7}"""u8.ToArray(),
            record => (int)record.ValueAt(3)! > 0 ? null : new ConfigurationDomainRejection(3));
        var route = new TargetedIntakeRoute<Unit, int>("Demo.Worker", "worker", "worker-v1",
            TargetedJsonContract<Unit>.Unit("input-v1"), TargetedJsonContract<int>.Scalar("result-v1"));

        await CheckFailure("bad", new(key, "4"),
            new(ConfigurationLayer.EnvironmentJson, null, new(JsonScalarErrorCode.TypeMismatch, "$[\"profileValue\"]")));
        File.WriteAllText(basePath, """{"baseValue":2,"overrideValue":8}""");
        await CheckFailure("missing", new(key, "4"),
            new(null, null, new(JsonScalarErrorCode.MissingField, "$[\"profileValue\"]")));
        await CheckFailure("valid", new(key, "-78901"),
            new(null, null, null, DomainError: new(ConfigurationDomainProblem.Rejected, "$[\"overrideValue\"]")));
        await CheckFailure("valid", new(unknown, "private-capture"),
            new(ConfigurationLayer.EnvironmentValues, null, null, new(ConfigurationEnvironmentProblem.UnknownKey, "$")));
        File.WriteAllText(basePath, """{"baseValue":2,"profileValue":8,"overrideValue":8}""");

        var host = new Host();
        var provider = new Provider();
        var store = new Intake();
        var dispatcher = new CheckedTargetedDispatcher<Unit, int>(app, route, store);
        var finishOpen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var starting = Start(host, provider, dispatcher, "valid", new(key, "4"), finishOpen.Task);
        try
        {
            await provider.Opened.Task.WaitAsync(wait);
            await Denied(dispatcher);
            Require(!host.IsReady && store.Count == 0 && provider.Reads == 0, "admission during startup");
        }
        finally { finishOpen.TrySetResult(); }

        Require(await starting.WaitAsync(wait) is null && host.IsReady, "valid configuration did not start");
        var receipt = await Demo.submit(dispatcher.ForSubmission(submission, route));
        Require(receipt.InvocationId == store.Invocation && store.Count == 1 && provider.Reads == 0, "unexpected dispatch");
        File.WriteAllText(validPath, """{"profileValue":9,"overrideValue":9}""");
        var result = await host.TryRunAsync(route.LocalKey, default).WaitAsync(wait);
        Require(result is { HasResult: true, Result: 1234 } && provider.Reads == 1, "expected original merged settings in Handle");
        Require(await host.StopAsync().WaitAsync(wait) is { CleanupFailed: false } && provider.Releases == 1, "provider cleanup");
        Console.WriteLine("configuration admission verified");

        async Task CheckFailure(string profile, KeyValuePair<string, string> capture, ConfigurationResolutionError expected)
        {
            var failedHost = new Host();
            var unopened = new Provider();
            var empty = new Intake();
            var caller = new CheckedTargetedDispatcher<Unit, int>(app, route, empty);
            var error = await Start(failedHost, unopened, caller, profile, capture, Task.CompletedTask).WaitAsync(wait);
            Require(error == new HostStartupFailure(HostStartupFailureKind.Configuration, expected), $"unexpected startup error: {error}");
            foreach (var detail in new[] { badPath, "private-file-value", key, unknown, "-78901", "private-capture" })
                Require(!error!.ToString().Contains(detail, StringComparison.Ordinal), "configuration error leaked source details");
            await Denied(caller);
            Require(!failedHost.IsReady && empty.Count == 0 && !unopened.Opened.Task.IsCompleted && unopened.Reads == 0,
                "failed configuration allowed work");
            Require(await failedHost.TryRunAsync(route.LocalKey, default).WaitAsync(wait) is null, "failed host ran Handle");
            await failedHost.StopAsync().WaitAsync(wait);
            Require(unopened.Releases == 0, "failure released a provider it never opened");
        }

        Task<HostStartupFailure?> Start(Host target, Provider supplied, CheckedTargetedDispatcher<Unit, int> caller,
            string profile, KeyValuePair<string, string> capture, Task finish) =>
            target.StartAsync(supplied, Configure, settings, profile, [capture],
                (owner, snapshot, token) => owner.Open(snapshot, finish, token), dispatcher: caller);

        async Task Denied(CheckedTargetedDispatcher<Unit, int> caller)
        {
            try { await Demo.submit(caller.ForSubmission(submission, route)); }
            catch (TargetedIntakeException error) when (error.Problem == TargetedIntakeProblem.HostUnavailable) { return; }
            throw new InvalidOperationException("generated Dispatch accepted while host was unavailable");
        }

        static CheckedHostDeclaration<Reader, Unit, int> Configure(Provider provider)
        {
            var config = new __DSharp_Hosting.ApplicationConfig();
            Demo.configure(config, provider);
            var declaration = config.GetDeclaration<Reader, Unit, int>();
            var recipe = declaration.Recipe;
            return new(recipe.Target, recipe.ResourceInterface, declaration.Provider, recipe.RequiresDispatcher,
                recipe.CreateActor, recipe.InvokeHandle);
        }

        static string Write(string name, string json)
        {
            var path = Path.GetFullPath(name);
            File.WriteAllText(path, json);
            return path;
        }

        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        sealed class Provider : __DSharp_Hosting.ResourceProvider<Reader>
        {
            internal TaskCompletionSource Opened { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal int Reads;
            internal int Releases;

            internal async ValueTask<OpenedHostProvider<Reader>> Open(JsonScalarRecord snapshot, Task finish, CancellationToken token)
            {
                Opened.SetResult();
                await finish.WaitAsync(token);
                return new(new Instance(this, snapshot), () => { Releases++; return ValueTask.CompletedTask; });
            }

            private sealed class Instance(Provider owner, JsonScalarRecord snapshot) : Reader
            {
                public int __dsharp_method_read()
                {
                    owner.Reads++;
                    return (int)snapshot.ValueAt(0)! * 1000 + (int)snapshot.ValueAt(1)! * 100 +
                        (int)snapshot.ValueAt(2)! * 10 + (int)snapshot.ValueAt(3)!;
                }
            }
        }

        sealed class Intake : ITargetedIntakeStore
        {
            internal Guid Invocation { get; } = Guid.NewGuid();
            internal int Count;
            public TimeSpan RetentionHorizon => TimeSpan.FromDays(1);
            public void ValidateReady(string applicationId) { }
            public Guid Accept(TargetedRequest request, Func<string?> selectImplementation, TargetedParentFence? parent)
            {
                Count++;
                if (request.Operation != TargetedOperation.Dispatch || request.RequestedTarget != "worker" ||
                    request.SubmissionId != "worker-call" || selectImplementation() != "worker-v1" || parent is not null)
                    throw new InvalidOperationException("unexpected checked admission");
                return Invocation;
            }
        }
        """";
}
