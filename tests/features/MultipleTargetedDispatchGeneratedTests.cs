using System.Diagnostics;
using System.Security;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class MultipleTargetedDispatchGeneratedTests
{
    [Fact]
    public async Task DispatchesDistinctCheckedTargetsThroughOneReadyHost()
    {
        var compilation = DSharpCompiler.Compile("""
            module Demo
            import DSharp.Hosting
            interface Reader { read(): int }
            type Request { amount: int }
            actor Read(reader: Reader) { Handle(message: Unit): int { reader.read() } }
            actor Describe(reader: Reader) {
                Handle(message: Request): string {
                    if reader.read() == message.amount { "same" } else { "different" }
                }
            }
            actor Large {
                canHandle(message: Request): bool { message.amount > 10 }
                Handle(message: Request): string { "large" }
            }
            fn configure(config: ApplicationConfig, provider: ResourceProvider<Reader>): Unit {
                config.Bind(provider)
                config.Register<Read>()
                config.Register<Describe>().SpecializeWith<Large>()
                ()
            }
            async fn submitRead() { await Dispatch<Read>(()) }
            async fn submitDescribe(message: Request) { await Dispatch<Describe>(message) }
            """, "multiple-targeted.ds");
        Assert.Empty(compilation.Diagnostics);
        Assert.NotNull(compilation.CSharp);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var runtime = Path.Combine(root.FullName, "src/DSharp.Runtime/bin/Release/net11.0/DSharp.Runtime.dll");
        Assert.True(File.Exists(runtime), $"Missing runtime assembly: {runtime}");

        var directory = Directory.CreateTempSubdirectory("dsharp-multiple-targeted-");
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
            Assert.Contains("multiple targeted dispatch verified", output);
        }
        finally { directory.Delete(recursive: true); }
    }

    private const string HostProgram = """
        using DSharp.Generated;
        using DSharp.Runtime;
        using Reader = DSharp.Generated.__DSharp_Interface_0;
        using Request = DSharp.Generated.__DSharp_Record_0;
        using Unit = DSharp.Generated.__DSharp_Unit;

        const string readerKey = "Demo.Read";
        const string descriptionKey = "Demo.Describe";
        var readRequest = new TargetedIntakeRoute<Unit, int>(readerKey, "read", "reader",
            TargetedJsonContract<Unit>.Unit("unit"), TargetedJsonContract<int>.Scalar("integer"));
        var request = new TargetedIntakeRoute<Request, string>(descriptionKey, "describe", "description",
            TargetedJsonContract<Request>.Record("request", new([new("amount", JsonRecordFieldKind.Integer)]), value => [value.amount]),
            TargetedJsonContract<string>.Scalar("text"));
        var provider = new Provider();
        var declaration = new __DSharp_Hosting.ApplicationConfig();
        Demo.configure(declaration, provider);
        var read = Adapt(declaration.GetDeclaration<Reader, Unit, int>(readerKey));
        var describe = Adapt(declaration.GetDeclaration<Reader, Request, string>(descriptionKey));
        var intake = new Intake();
        var dispatcher = new CheckedTargetedDispatcher("app", intake,
            [new CheckedTargetedRoute<Unit, int>(readRequest), new CheckedTargetedRoute<Request, string>(request,
                new Dictionary<Type, string> { [describe.Specializations.Single().ActorType] = "large" })]);
        var host = new CheckedApplicationHost<Reader>();
        var settings = new ConfigurationRegistration(new([]), [new("default", null)], [], defaults: "{}"u8.ToArray());
        var readScope = dispatcher.ForRouteSubmission("read-1", readRequest);
        var describeScope = dispatcher.ForRouteSubmission("describe-1", request);
        await Refuse(() => Demo.submitRead(readScope), TargetedIntakeProblem.HostUnavailable);
        var failure = await host.StartRoutesAsync(provider, _ => [read, describe], settings, "default", [],
            (supplied, _, _) => ValueTask.FromResult(new OpenedHostProvider<Reader>(supplied, () => ValueTask.CompletedTask)),
            dispatcher: dispatcher);
        Require(failure is null, $"Unexpected startup failure: {failure}");
        await Refuse(() => Demo.submitDescribe(readScope, new Request(12)), TargetedIntakeProblem.UnknownTarget);
        var first = await Demo.submitRead(readScope);
        var second = await Demo.submitDescribe(describeScope, new Request(12));
        var third = await Demo.submitDescribe(dispatcher.ForRouteSubmission("describe-2", request), new Request(4));
        Require(intake.Accepted.SequenceEqual([
            ("read-1", "read", "reader", "{}", first.InvocationId),
            ("describe-1", "describe", "large", "{\"amount\":12}", second.InvocationId),
            ("describe-2", "describe", "description", "{\"amount\":4}", third.InvocationId)]), "Unexpected generated dispatches");
        await host.StopAsync();
        await Refuse(() => Demo.submitDescribe(describeScope, new Request(12)), TargetedIntakeProblem.HostUnavailable);
        Console.WriteLine("multiple targeted dispatch verified");

        static CheckedHostDeclaration<Reader, TMessage, TResult> Adapt<TMessage, TResult>(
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

        static async Task Refuse(Func<Task> submission, TargetedIntakeProblem expected)
        {
            try { await submission(); }
            catch (TargetedIntakeException failure) when (failure.Problem == expected) { return; }
            throw new InvalidOperationException($"Expected {expected}.");
        }

        static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

        sealed class Provider : __DSharp_Hosting.ResourceProvider<Reader>, Reader
        {
            public int __dsharp_method_read() => throw new InvalidOperationException("Admission ran Handle.");
        }

        sealed class Intake : ITargetedIntakeStore
        {
            internal readonly List<(string Id, string Target, string Selection, string Payload, Guid? Invocation)> Accepted = [];
            public TimeSpan RetentionHorizon => TimeSpan.FromDays(1);
            public void ValidateReady(string applicationId)
            {
                if (applicationId != "app") throw new InvalidOperationException("Wrong dispatcher application.");
            }
            public Guid Accept(TargetedRequest request, Func<string?> selectImplementation, TargetedParentFence? parent)
            {
                if (parent is not null || request.Operation != TargetedOperation.Dispatch)
                    throw new InvalidOperationException("Expected detached Dispatch.");
                var id = Guid.NewGuid();
                Accepted.Add((request.SubmissionId, request.RequestedTarget, selectImplementation()!,
                    System.Text.Encoding.UTF8.GetString(request.Payload), id));
                return id;
            }
        }
        """;
}
