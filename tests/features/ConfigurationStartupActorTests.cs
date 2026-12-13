using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class ConfigurationStartupActorTests
{
    [Fact]
    public async Task TestHostAdmitsAGeneratedActorOnlyWithValidatedSettings()
    {
        const string source = """
            module Demo
            type Request {
                value: int
                factor: int
                offset: int
            }
            actor Worker { Handle(message: Request): int { message.value * message.factor + message.offset } }
            """;
        var compiled = DSharpCompiler.Compile(source, "configuration-startup-actor.ds");
        Assert.True(compiled.CSharp is not null && compiled.Diagnostics.Count == 0, string.Join("; ", compiled.Diagnostics));
        Assert.Single(compiled.Actors);

        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Built runtime assembly missing: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-config-startup-actor-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), compiled.CSharp!);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"), HostProgram);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.csproj"), $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType>
                    <AssemblyName>DSR</AssemblyName>
                    <TargetFramework>net11.0</TargetFramework>
                    <ImplicitUsings>enable</ImplicitUsings>
                    <Nullable>enable</Nullable>
                    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
                  </PropertyGroup>
                  <ItemGroup><Reference Include="DSharp.Runtime"><HintPath>{SecurityElement.Escape(runtime)}</HintPath></Reference></ItemGroup>
                </Project>
                """);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "global.json"),
                """{"sdk":{"version":"11.0.100","rollForward":"disable"}}""");
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "NuGet.Config"),
                "<configuration><packageSources><clear/></packageSources></configuration>");

            await Run(directory.FullName, "build", "Generated.csproj", "--configuration", "Release", "--nologo");
            var output = await Run(directory.FullName, Path.Combine(directory.FullName, "bin/Release/net11.0/DSR.dll"));
            Assert.Contains("configuration test host passed", output);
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
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Configuration test host timed out."); }
        var output = await stdout + await stderr;
        Assert.True(process.ExitCode == 0, $"Configuration test host failed: {output}");
        return output;
    }

    private const string HostProgram = """
        using System.Reflection;
        using DSharp.Runtime;

        static class Program
        {
            static void Require(bool value, string message) { if (!value) throw new Exception(message); }

            static async Task Main()
            {
                const string application = "configuration-test";
                const string factorKey = "APP_FACTOR";
                var actorType = typeof(Program).Assembly.GetTypes().Single(type => type.Name == "__DSharp_Actor_0");
                var handle = actorType.GetMethod("__dsharp_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var messageType = handle.GetParameters()[0].ParameterType;
                var store = new VolatileTargetedStore(TimeSpan.FromMinutes(1));
                store.InitializeClock(DateTimeOffset.UnixEpoch);
                var captures = 0;
                var validations = 0;
                var actors = 0;
                var calls = 0;

                string WriteSettings(string name, string json)
                {
                    var path = Path.GetFullPath(name);
                    File.WriteAllText(path, json);
                    return path;
                }

                var baseFile = WriteSettings("base.json", "{\"factor\":4}");
                var goodFile = WriteSettings("profile.json", "{\"factor\":6}");
                var badFile = WriteSettings("private-config.json", "{\"factor\":\"private-value\"}");
                var schema = new JsonScalarRecordSchema([new("factor", JsonRecordFieldKind.Integer), new("offset", JsonRecordFieldKind.Integer)]);
                var registration = new ConfigurationRegistration(schema,
                    [new("ready", new(goodFile, true)), new("bad-file", new(badFile, true))],
                    [new(factorKey, "factor", ConfigurationEnvironmentFormat.Json)], new(baseFile, true),
                    "{\"factor\":1,\"offset\":2}"u8.ToArray(), settings =>
                    {
                        validations++;
                        return (int)settings.ValueAt(0)! > 0 ? null : new ConfigurationDomainRejection(0);
                    });

                IEnumerable<KeyValuePair<string, string>> Capture(string value)
                {
                    captures++;
                    yield return new(factorKey, value);
                }

                async Task<(ConfigurationResolutionError? Error, int? Value)> Start(string submission, string profile, string value)
                {
                    var (settings, error) = registration.ResolveCaptured(profile, Capture(value));
                    if (settings is null) return (error, null);

                    var factor = (int)settings.ValueAt(0)!;
                    var offset = (int)settings.ValueAt(1)!;
                    var recipe = AttemptExecutionRecipe<int>.Create<object, object>("worker",
                        record => Activator.CreateInstance(messageType, (int)record.Request.Payload[0], factor, offset)!,
                        (_, _, _) => ValueTask.CompletedTask,
                        (_, _) =>
                        {
                            actors++;
                            return Activator.CreateInstance(actorType, BindingFlags.Instance | BindingFlags.NonPublic, null, [], null)!;
                        },
                        (actor, message, _) =>
                        {
                            calls++;
                            return (Task<int>)handle.Invoke(actor, [message])!;
                        });
                    var catalog = new AttemptExecutionCatalog<int>([recipe]);
                    var request = new TargetedRequest(application, submission, TargetedOperation.Dispatch, "worker", [6], [1], []);
                    var id = Guid.NewGuid();
                    Require(store.Accept(request, id, "worker").Kind == TargetedAcceptKind.Created, "expected accepted submission");
                    var claim = store.Claim(application, submission, id, Guid.NewGuid(), Guid.NewGuid(), TimeSpan.FromSeconds(30));
                    var result = await catalog.Observe(new ClaimedAttempt(claim)).WaitAsync(TimeSpan.FromSeconds(10));
                    Require(result.HasResult && result.SetupException is null && result.HandleException is null && result.CleanupException is null,
                        "expected a complete generated attempt");
                    return (null, result.Result);
                }

                var bad = await Start("bad", "bad-file", "7");
                var badFileError = new ConfigurationResolutionError(ConfigurationLayer.EnvironmentJson, null,
                    new JsonScalarError(JsonScalarErrorCode.TypeMismatch, "$[\"factor\"]"));
                Require(bad.Error is { } reported && reported == badFileError && bad.Value is null &&
                    !reported.ToString().Contains("private-", StringComparison.Ordinal),
                    "expected a redacted profile error");
                Require(store.Lookup(application, "bad") is null && captures == 0 && validations == 0 && actors == 0 && calls == 0,
                    "invalid profile must stop before capture, validation or admission");

                var rejected = await Start("rejected", "ready", "-1");
                var rejectedDomain = new ConfigurationDomainError(ConfigurationDomainProblem.Rejected, "$[\"factor\"]");
                Require(rejected.Error?.DomainError == rejectedDomain && rejected.Value is null, "expected a redacted domain rejection");
                Require(store.Lookup(application, "rejected") is null && captures == 1 && validations == 1 && actors == 0 && calls == 0,
                    "rejected settings must stop before admission");

                var valid = await Start("valid", "ready", "7");
                Require(valid.Error is null && valid.Value == 44 && store.Lookup(application, "valid") is not null,
                    "the generated actor must use the captured factor and default offset");
                Require(captures == 2 && validations == 2 && actors == 1 && calls == 1, "only validated settings admit an attempt");
                Console.WriteLine("configuration test host passed");
            }
        }
        """;
}
