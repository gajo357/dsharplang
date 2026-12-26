using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class PinnedSpecializedExecutionFixtureTests
{
    [Fact]
    public void EmitsFactoriesAndHandlersForAllActorsInTheCheckedRecipe()
    {
        var compilation = DSharpCompiler.Compile(Source, "specialized-generated.ds");
        Assert.Empty(compilation.Diagnostics);
        Assert.NotNull(compilation.Startup);
        Assert.NotNull(compilation.CSharp);
        Assert.Equal(2, compilation.Startup.Specializations.Count);
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(compilation.CSharp, "CreateActor = ").Count);
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(compilation.CSharp, "InvokeHandle = ").Count);
        Assert.Contains("__DSharp_Actor_0(resource)", compilation.CSharp);
        Assert.Contains("__DSharp_Actor_1(resource)", compilation.CSharp);
        Assert.Contains("__DSharp_Actor_2()", compilation.CSharp);
    }

    internal const string Source = """
        module SpecializedGenerated
        import DSharp.Hosting

        type Request { amount: int }
        interface Reader { async read(value: int): int }

        actor Fallback(reader: Reader) {
            Handle(message: Request): Result<int, string> { Success(await reader.read(0)) }
        }

        actor First(reader: Reader) {
            canHandle(message: Request): bool { message.amount > 2 }
            Handle(message: Request): Result<int, string> { Success(await reader.read(message.amount)) }
        }

        actor Second {
            canHandle(message: Request): bool { message.amount > 0 }
            Handle(message: Request): Result<int, string> { Error("declined") }
        }

        fn configure(config: ApplicationConfig, reader: ResourceProvider<Reader>): Unit {
            config.Bind(reader)
            config.Register<Fallback>().SpecializeWith<First>().SpecializeWith<Second>()
            ()
        }

        async fn submit(message: Request) { await Dispatch<Fallback>(message) }
        """ + "\n";
}
