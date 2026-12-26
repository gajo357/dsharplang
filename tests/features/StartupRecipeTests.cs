using System.Diagnostics;
using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class StartupRecipeTests
{
    private const string Header = """
        module Demo
        import DSharp.Hosting
        interface Reader { read(): int }
        interface Writer { write(): Unit }
        actor ReadNumber(reader: Reader) { Handle(message: Unit): int { reader.read() } }
        actor Another(reader: Reader) { Handle(message: Unit): int { reader.read() } }

        """;

    private const string Ready = """
        fn configure(config: ApplicationConfig, provider: ResourceProvider<Reader>): Unit {
            config.Bind(provider)
            config.Register<ReadNumber>()
            ()
        }
        """;

    [Fact]
    public async Task CliCompilesAndHostDeclaresAnInertRecipe()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "DSharp.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var cli = Path.Combine(root.FullName, "src/DSharp.Cli/bin/Release/net11.0/dsharp.dll");
        var directory = Directory.CreateTempSubdirectory("dsharp-startup-");
        try
        {
            var source = Header + Ready;
            var path = Path.Combine(directory.FullName, "startup.ds");
            await File.WriteAllTextAsync(path, source);
            var compilation = DSharpCompiler.Compile(source, path);
            Assert.Empty(compilation.Diagnostics);
            var recipe = Assert.IsType<BoundStartupRecipe>(compilation.Startup);
            Assert.Equal("configure", recipe.Entry);
            Assert.Equal("Demo.ReadNumber", recipe.Actor.Name);
            Assert.Equal("Demo.Reader", recipe.ResourceInterface);
            Assert.Equal("Unit", recipe.Actor.InputType);
            Assert.Equal("int", recipe.Actor.ResultType);
            foreach (var (location, name) in new[] { (recipe.EntrySource, "configure"), (recipe.BindingSource, "Bind"), (recipe.RegistrationSource, "Register") })
            {
                Assert.Equal(path, location.Path);
                Assert.Equal(name, source.Substring(location.Span.Start, location.Span.Length));
            }

            var check = await Run(directory.FullName, cli, "check", path);
            Assert.Equal("", check);
            var generated = Path.Combine(directory.FullName, "generated");
            await Run(directory.FullName, cli, "compile", path, generated);
            Assert.Equal(compilation.CSharp, await File.ReadAllTextAsync(Path.Combine(generated, "Generated.cs")));
            await File.WriteAllTextAsync(Path.Combine(generated, "Program.cs"), HostProgram);
            await Run(generated, "build", "Generated.csproj", "-p:OutputType=Exe", "--nologo");
            Assert.Contains("inert declaration verified", await Run(generated, Path.Combine(generated, "bin", "Debug", "net11.0", "Generated.dll")));
        }
        finally { directory.Delete(recursive: true); }
    }

    [Theory]
    [InlineData("config.Register<ReadNumber>()", "Missing startup resource binding")]
    [InlineData("config.Bind(provider)\nconfig.Bind(provider)\nconfig.Register<ReadNumber>()", "Duplicate startup resource binding")]
    [InlineData("config.Bind(provider)\nconfig.Register<ReadNumber>()\nconfig.Register<ReadNumber>()", "Duplicate startup registration")]
    [InlineData("config.Bind(provider)\nconfig.Register<ReadNumber>()\nconfig.Register<Another>()\nconfig.Register<Another>()", "Duplicate startup registration")]
    [InlineData("config.Bind(provider)\nconfig.Register<Reader>()", "declared actor type")]
    [InlineData("config.Bind(provider)\nconfig.Register<Unknown>()", "declared actor type")]
    [InlineData("config.Bind(provider)\nconfig.Register<ReadNumber>(provider)", "one explicit actor type")]
    [InlineData("config.Bind(provider)\nconfig.Register<ReadNumber>().SpecializeWith<Another>()", "top-level Bind and Register")]
    [InlineData("config.Bind(provider)\nconfig.SubscribeTo<ReadNumber>()", "only Bind and Register")]
    [InlineData("config.Bind<Reader>(provider)\nconfig.Register<ReadNumber>()", "parameter directly")]
    [InlineData("config.Bind(config)\nconfig.Register<ReadNumber>()", "parameter directly")]
    [InlineData("config.Bind((provider))\nconfig.Register<ReadNumber>()", "parameter directly")]
    [InlineData("let copy = config\ncopy.Bind(provider)\nconfig.Register<ReadNumber>()", "top-level Bind and Register")]
    [InlineData("let capture = () => provider\nconfig.Bind(provider)\nconfig.Register<ReadNumber>()", "top-level Bind and Register")]
    [InlineData("sink(provider)\nconfig.Bind(provider)\nconfig.Register<ReadNumber>()", "top-level Bind and Register")]
    [InlineData("let data = [provider]\nconfig.Bind(provider)\nconfig.Register<ReadNumber>()", "top-level Bind and Register")]
    [InlineData("return provider", "top-level Bind and Register")]
    public void RejectsInvalidStatements(string body, string expected)
    {
        var source = Header + "fn configure(config: ApplicationConfig, provider: ResourceProvider<Reader>): Unit {\n" + body + "\n()\n}";
        var diagnostic = AssertRejected(source, expected);
        Assert.True(diagnostic.Span.Line > 6);
    }

    [Theory]
    [InlineData("fn configure(config: ApplicationConfig?, provider: ResourceProvider<Reader>): Unit { () }", "first parameter")]
    [InlineData("fn configure(provider: ResourceProvider<Reader>, config: ApplicationConfig): Unit { () }", "first parameter")]
    [InlineData("async fn configure(config: ApplicationConfig, provider: ResourceProvider<Reader>): Unit { () }", "synchronous")]
    [InlineData("fn configure<T>(config: ApplicationConfig, provider: ResourceProvider<Reader>): Unit { () }", "non-generic")]
    [InlineData("fn configure(config: ApplicationConfig): Unit { () }", "one ResourceProvider<T>")]
    [InlineData("fn configure(config: ApplicationConfig, provider: ResourceProvider<Reader>?): Unit { () }", "one ResourceProvider<T>")]
    [InlineData("fn configure(config: ApplicationConfig, provider: ResourceProvider<List<ResourceProvider<Reader>>>): Unit { () }", "only as direct startup parameters")]
    [InlineData("fn escape(): ApplicationConfig { () }", "only as direct startup parameters")]
    [InlineData("type Message { provider: ResourceProvider<Reader> }", "only as direct startup parameters")]
    public void RejectsInvalidCapabilitySignatures(string declaration, string expected) => AssertRejected(Header + declaration, expected);

    [Fact]
    public void RequiresExactNominalInterfaceAndOneEntry()
    {
        AssertRejected(Header + Ready.Replace("ResourceProvider<Reader>", "ResourceProvider<Writer>"), "requires a resource binding for 'Demo.Reader'");
        AssertRejected(Header + Ready.Replace("ResourceProvider<Reader>", "ResourceProvider<int>"), "requires a declared interface type");
        AssertRejected(Header + Ready + "\n" + Ready.Replace("fn configure", "fn initialize"), "Only one startup entry");
        var callable = DSharpCompiler.Compile(Header + Ready + "\nfn use(): Unit { configure((), ()) }");
        Assert.Null(callable.CSharp);
        Assert.Null(callable.Startup);
        Assert.Single(callable.Diagnostics);
        var unimported = DSharpCompiler.Compile(Header.Replace("import DSharp.Hosting\n", "") + Ready);
        Assert.Null(unimported.CSharp);
        Assert.Null(unimported.Startup);
        Assert.Single(unimported.Diagnostics);
        var constructed = DSharpCompiler.Compile(Header + "fn create(): Unit { DSharp.Hosting.ApplicationConfig()\n()\n}");
        Assert.Null(constructed.CSharp);
        Assert.Null(constructed.Startup);
        Assert.Single(constructed.Diagnostics);
    }

    [Fact]
    public void ResolvesActorsAndInterfacesAcrossModules()
    {
        var startup = new SourceFile("start.ds", "module Demo\nimport DSharp.Hosting\nimport Business\nimport Other\n" +
            Ready.Replace("ResourceProvider<Reader>", "DSharp.Hosting.ResourceProvider<Business.Reader>")
                .Replace("ApplicationConfig", "DSharp.Hosting.ApplicationConfig"));
        var business = new SourceFile("business.ds", "module Business\ninterface Reader { read(): int }\n" +
            "actor ReadNumber(dependency: Reader) { Handle(message: Unit): int { dependency.read() } }");
        var other = new SourceFile("other.ds", "module Other\ninterface Reader { read(): int }");
        var compiled = DSharpCompiler.Compile([startup, other, business]);
        Assert.Empty(compiled.Diagnostics);
        var recipe = Assert.IsType<BoundStartupRecipe>(compiled.Startup);
        Assert.Equal("Business.ReadNumber", recipe.Actor.Name);
        Assert.Equal("Business.Reader", recipe.ResourceInterface);
        Assert.Equal(business.Path, recipe.Actor.SourcePath);
        Assert.Equal(startup.Path, recipe.BindingSource.Path);

        var wrong = startup with { Text = startup.Text.Replace("Business.Reader", "Other.Reader") };
        var diagnostic = Assert.Single(DSharpCompiler.Compile([business, wrong, other]).Diagnostics);
        Assert.Equal("DS2049", diagnostic.Code);
        Assert.Equal(startup.Path, diagnostic.Path);
        Assert.Contains("startup provider binds 'Other.Reader'", diagnostic.Message);
    }

    [Fact]
    public void OrdinarySameNamedTypesAndMembersRetainTheirMeaning()
    {
        var compiled = DSharpCompiler.Compile("""
            module Demo
            import DSharp.Hosting
            type ApplicationConfig { value: int }
            type ResourceProvider<T> { value: T }
            extend ApplicationConfig {
                fn Bind(self, value: int): int { self.value + value }
                fn Register(self): int { self.value }
            }
            fn configure(config: ApplicationConfig, provider: ResourceProvider<int>): int {
                config.Bind(provider.value) + config.Register()
            }
            """);
        Assert.Empty(compiled.Diagnostics);
        Assert.NotNull(compiled.CSharp);
        Assert.Null(compiled.Startup);
        Assert.DoesNotContain("__DSharp_Hosting", compiled.CSharp);
    }

    private static Diagnostic AssertRejected(string source, string expected)
    {
        var compilation = DSharpCompiler.Compile(source, "bad-startup.ds");
        Assert.Null(compilation.CSharp);
        Assert.Null(compilation.Startup);
        var diagnostic = Assert.Single(compilation.Diagnostics);
        Assert.Equal("DS2049", diagnostic.Code);
        Assert.Equal("bad-startup.ds", diagnostic.Path);
        Assert.Contains(expected, diagnostic.Message);
        return diagnostic;
    }

    private static async Task<string> Run(string directory, params string[] args)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment.Remove("DSHARP_RUNTIME_ASSEMBLY");
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start dotnet.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("Startup recipe test timed out."); }
        Assert.True(process.ExitCode == 0, $"dotnet exited {process.ExitCode}: {await stdout}{await stderr}");
        return await stdout;
    }

    private const string HostProgram = """
        using System;
        using System.Reflection;
        using System.Threading.Tasks;
        using DSharp.Generated;

        var provider = new Provider(42);
        var secondProvider = new Provider(61);
        var recipe = Demo.__DSharp_Startup;
        Require(recipe.Target == "Demo.ReadNumber" && recipe.ResourceInterface == "Demo.Reader");
        Require(recipe.ResourceType == typeof(__DSharp_Interface_0) && recipe.MessageType == typeof(__DSharp_Unit) && recipe.ResultType == typeof(int));
        Require(recipe.Binding.Line == 8 && recipe.Registration.Line == 9 && recipe.Handle.Line == 5);
        Require(provider.Opens == 0 && provider.Reads == 0);

        var config = new __DSharp_Hosting.ApplicationConfig();
        var secondConfig = new __DSharp_Hosting.ApplicationConfig();
        Demo.configure(config, provider);
        Demo.configure(secondConfig, secondProvider);
        var declaration = config.GetDeclaration<__DSharp_Interface_0, __DSharp_Unit, int>();
        Require(ReferenceEquals(declaration.Recipe, recipe) && ReferenceEquals(declaration.Provider, provider));
        Require(ReferenceEquals(secondConfig.GetDeclaration<__DSharp_Interface_0, __DSharp_Unit, int>().Provider, secondProvider));
        var repeated = false;
        try { Demo.configure(config, secondProvider); }
        catch (InvalidOperationException) { repeated = true; }
        Require(repeated && ReferenceEquals(config.GetDeclaration<__DSharp_Interface_0, __DSharp_Unit, int>().Provider, provider));
        Require(provider.Opens == 0 && provider.Reads == 0 && secondProvider.Opens == 0 && secondProvider.Reads == 0);

        const BindingFlags internalInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        var actor = Activator.CreateInstance(recipe.ActorType, internalInstance, null, new object[] { provider.Open() }, null);
        var handle = recipe.ActorType.GetMethod("__dsharp_handle", internalInstance);
        Require(await (Task<int>)handle.Invoke(actor, new object[] { default(__DSharp_Unit) }) == 42);
        Require(provider.Opens == 1 && provider.Reads == 1 && secondProvider.Opens == 0 && secondProvider.Reads == 0);
        Console.WriteLine("inert declaration verified");

        static void Require(bool condition) { if (!condition) throw new Exception("Incorrect startup recipe"); }

        sealed class Provider(int value) : __DSharp_Hosting.ResourceProvider<__DSharp_Interface_0>, __DSharp_Interface_0
        {
            public int Opens { get; private set; }
            public int Reads { get; private set; }
            public __DSharp_Interface_0 Open() { Opens++; return this; }
            public int __dsharp_method_read() { Reads++; return value; }
        }
        """;
}
