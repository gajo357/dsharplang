using System.Diagnostics;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class SubscriptionStartupRecipeTests
{
    private const string Actors = """
        module Business
        interface Reader { read(): int }
        type Notice { amount: int }
        type Similar { amount: int }
        type Envelope<T> { value: T }
        actor Audit(reader: Reader) { Handle(message: Notice): int { reader.read() } }
        actor First {
            canHandle(message: Notice): bool { message.amount > 0 }
            Handle(message: Notice): int { message.amount }
        }
        actor Index(reader: Reader) { Handle(message: Notice): int { reader.read() } }
        actor DirectOnly(reader: Reader) { Handle(message: Unit): int { reader.read() } }
        actor Scalar(reader: Reader) { Handle(message: int): int { reader.read() } }
        actor Boxed(reader: Reader) { Handle(message: Envelope<int>): int { reader.read() } }
        """;

    private static SourceFile Entry(string body) => new("startup.ds", $$"""
        module Demo
        import Business
        import DSharp.Hosting

        fn configure(config: ApplicationConfig, reader: ResourceProvider<Reader>): Unit {
            config.Bind(reader)
            {{body}}
            ()
        }
        """);

    [Fact]
    public async Task EmitsTypedInertSubscriptionsForExplicitPublicTargets()
    {
        var entry = Entry("""
            config.Register<Audit>()
                .SpecializeWith<First>()
                .SubscribeTo<Business.Notice>("notice.audit")
                .SubscribeTo<Notice>(" notice.Audit ")
            config.Register<Index>().SubscribeTo<Notice>("notice.index")
            config.Register<DirectOnly>()
            """);
        var compiled = DSharpCompiler.Compile([entry, new("actors.ds", Actors)]);
        Assert.Empty(compiled.Diagnostics);
        Assert.Collection(compiled.StartupTargets,
            audit =>
            {
                Assert.Equal("Business.First", Assert.Single(audit.Specializations).Actor.Name);
                Assert.Equal(["notice.audit", " notice.Audit "], audit.Subscriptions.Select(item => item.Id));
                var subscription = audit.Subscriptions[0];
                Assert.Equal("Business.Notice", subscription.Message);
                Assert.Equal("Business.Audit", subscription.Target);
                AssertLocation(subscription.DeclarationSource, "SubscribeTo");
                AssertLocation(subscription.MessageSource, "Business.Notice");
                AssertLocation(subscription.IdSource, "\"notice.audit\"");
            },
            index => Assert.Equal("notice.index", Assert.Single(index.Subscriptions).Id),
            direct => Assert.Empty(direct.Subscriptions));
        await RunGenerated(compiled.CSharp!);

        void AssertLocation(StartupSource location, string expected)
        {
            Assert.Equal(entry.Path, location.Path);
            Assert.Equal(expected, entry.Text.Substring(location.Span.Start, location.Span.Length));
        }
    }

    [Fact]
    public void PreservesDecodedOrdinalIdentityAndExactClosedMessageTypes()
    {
        var entry = Entry("""
            config.Register<Boxed>().SubscribeTo<Business.Envelope<int>>("notice.\u00e9")
                .SubscribeTo<Envelope<int>>("notice.\u0065\u0301")
                .SubscribeTo<Envelope<int>>("NOTICE.\u00e9")
            config.Register<DirectOnly>().SubscribeTo<Unit>("direct")
            """);
        var compiled = DSharpCompiler.Compile([entry, new("actors.ds", Actors)]);
        Assert.Empty(compiled.Diagnostics);
        Assert.Equal(["notice.é", "notice.e\u0301", "NOTICE.é"],
            compiled.StartupTargets[0].Subscriptions.Select(item => item.Id));
        Assert.All(compiled.StartupTargets[0].Subscriptions,
            item => Assert.Equal("Business.Envelope<int>", item.Message));
        Assert.Equal("Unit", Assert.Single(compiled.StartupTargets[1].Subscriptions).Message);
    }

    [Theory]
    [InlineData("config.Register<Audit>().SubscribeTo<Notice>(\"same\").SubscribeTo<Notice>(\"same\")", "Duplicate subscription ID")]
    [InlineData("config.Register<Audit>().SubscribeTo<Notice>(\"same\")\nconfig.Register<Index>().SubscribeTo<Notice>(\"s\\u0061me\")", "Duplicate subscription ID")]
    [InlineData("config.Register<Audit>().SubscribeTo<Notice>(\"   \")", "non-whitespace")]
    [InlineData("config.Register<Audit>().SubscribeTo<Notice>(\"x\\u0000\")", "no NUL")]
    [InlineData("config.Register<Audit>().SubscribeTo<Notice>(\"\\uD800\")", "well-formed UTF-16")]
    [InlineData("config.Register<Audit>().SubscribeTo<Notice>(\"one\" + \"two\")", "ordinary string literal")]
    [InlineData("config.Register<Audit>().SubscribeTo<Notice>()", "one subscription ID")]
    [InlineData("config.Register<Audit>().SubscribeTo(\"one\")", "explicit message type")]
    [InlineData("config.Register<Audit>().SubscribeTo<Notice>(\"one\", \"two\")", "one subscription ID")]
    [InlineData("config.Register<Audit>().SubscribeTo<Similar>(\"one\")", "match Handle input 'Business.Notice'")]
    [InlineData("config.Register<Boxed>().SubscribeTo<Envelope<string>>(\"one\")", "match Handle input 'Business.Envelope<int>'")]
    [InlineData("config.Register<Audit>().SubscribeTo<Missing>(\"one\")", "supported declared record or union")]
    [InlineData("config.Register<Scalar>().SubscribeTo<int>(\"one\")", "supported declared record or union")]
    [InlineData("config.Register<Audit>().SubscribeTo<Notice>(\"one\").SpecializeWith<First>()", "must follow all SpecializeWith")]
    [InlineData("config.SubscribeTo<Notice>(\"one\")", "top-level Bind and Register")]
    [InlineData("let chain = config.Register<Audit>().SubscribeTo<Notice>(\"one\")", "top-level Bind and Register")]
    public void RejectsInvalidDeclarations(string body, string message)
    {
        var result = DSharpCompiler.Compile([Entry(body), new("actors.ds", Actors)]);
        Assert.Empty(result.StartupTargets);
        Assert.Null(result.CSharp);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("DS2049", diagnostic.Code);
        Assert.Equal("startup.ds", diagnostic.Path);
        Assert.Contains(message, diagnostic.Message);
    }

    [Fact]
    public void SameNamedOrdinaryMembersKeepTheirResolution()
    {
        var result = DSharpCompiler.Compile("""
            module Ordinary
            import DSharp.Hosting
            type ApplicationConfig { value: int }
            extend ApplicationConfig {
                fn SubscribeTo(self, id: string): int { self.value }
            }
            fn normal(config: ApplicationConfig): int { config.SubscribeTo("ordinary") }
            """);
        Assert.Empty(result.Diagnostics);
        Assert.NotNull(result.CSharp);
        Assert.Empty(result.StartupTargets);
    }

    private static async Task RunGenerated(string csharp)
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-subscriptions-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.cs"), csharp);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Program.cs"), Host);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Generated.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType>
                    <TargetFramework>net11.0</TargetFramework>
                    <UseAppHost>false</UseAppHost>
                  </PropertyGroup>
                </Project>
                """);
            using var process = Process.Start(new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = directory.FullName,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                ArgumentList = { "run", "--project", "Generated.csproj" }
            })!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { process.Kill(entireProcessTree: true); throw; }
            Assert.True(process.ExitCode == 0, $"{await stdout}{await stderr}");
            Assert.Contains("subscriptions verified", await stdout);
        }
        finally { directory.Delete(recursive: true); }
    }

    private const string Host = """
        using System;
        using DSharp.Generated;

        var audit = Demo.__DSharp_Startup;
        var index = Demo.__DSharp_Startup_1;
        var direct = Demo.__DSharp_Startup_2;
        var provider = new Reader();
        var config = new __DSharp_Hosting.ApplicationConfig();
        Demo.configure(config, provider);

        var declaration = config.GetDeclaration<__DSharp_Interface_0, __DSharp_Record_0, int>("Business.Audit");
        Require(ReferenceEquals(declaration.Recipe, audit) && ReferenceEquals(declaration.Provider, provider));
        Require(audit.Specializations.Count == 1 && audit.Specializations[0].Actor == "Business.First");
        Require(audit.Subscriptions.Count == 2 && index.Subscriptions.Count == 1 && direct.Subscriptions.Count == 0);
        var first = audit.Subscriptions[0];
        Require(first.Id == "notice.audit" && audit.Subscriptions[1].Id == " notice.Audit ");
        Require(first.Message == "Business.Notice" && first.MessageType == audit.MessageType && first.Target == audit.Target);
        Require(first.Declaration.Path == "startup.ds" && first.MessageSource.Length == "Business.Notice".Length);
        Require(first.IdSource.Length == "\"notice.audit\"".Length && first.IdSource.Start > first.MessageSource.Start);
        Require(index.Subscriptions[0].Target == index.Target && provider.Calls == 0);
        var actor = audit.CreateActor(provider, null);
        Require(await audit.InvokeHandle(actor, new __DSharp_Record_0(1)) == 42 && provider.Calls == 1);
        Console.WriteLine("subscriptions verified");

        static void Require(bool condition) { if (!condition) throw new InvalidOperationException("Subscription recipe assertion failed."); }

        sealed class Reader : __DSharp_Hosting.ResourceProvider<__DSharp_Interface_0>, __DSharp_Interface_0
        {
            public int Calls { get; private set; }
            public int __dsharp_method_read() { Calls++; return 42; }
        }
        """;
}
