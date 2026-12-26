using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class MultipleTargetExecutionGeneratedTests
{
    [Fact]
    public void EmitsTypedExecutionRecipesForBothTargets()
    {
        var compilation = DSharpCompiler.Compile(Source, "multiple-target-execution.ds");
        Assert.Empty(compilation.Diagnostics);
        Assert.NotNull(compilation.CSharp);
        Assert.Contains("StartupRecipe<__DSharp_Interface_0, __DSharp_Unit, int>", compilation.CSharp);
        Assert.Contains("StartupRecipe<__DSharp_Interface_0, __DSharp_Record_0, string>", compilation.CSharp);
        Assert.Equal(4, System.Text.RegularExpressions.Regex.Matches(compilation.CSharp, "InvokeHandle = ").Count);
        Assert.Contains("__DSharp_Actor_2(resource)", compilation.CSharp);
        Assert.Contains("__DSharp_Actor_3()", compilation.CSharp);
    }

    internal const string Source = """
        module MultipleTargets
        import DSharp.Hosting
        type Request { amount: int }
        interface Reader { async read(value: int): int }

        actor Read(reader: Reader) {
            Handle(message: Unit): int { await reader.read(7) }
        }

        actor Describe(reader: Reader) {
            Handle(message: Request): string { "fallback" }
        }

        actor First(reader: Reader) {
            canHandle(message: Request): bool { message.amount > 2 }
            Handle(message: Request): string {
                if await reader.read(message.amount) == message.amount { "first" } else { "unexpected" }
            }
        }

        actor Second {
            canHandle(message: Request): bool { message.amount > 0 }
            Handle(message: Request): string { "second" }
        }

        fn configure(config: ApplicationConfig, reader: ResourceProvider<Reader>): Unit {
            config.Bind(reader)
            config.Register<Read>()
            config.Register<Describe>().SpecializeWith<First>().SpecializeWith<Second>()
            ()
        }

        async fn submitRead() { await Dispatch<Read>(()) }
        async fn submitDescribe(message: Request) { await Dispatch<Describe>(message) }
        """ + "\n";
}
