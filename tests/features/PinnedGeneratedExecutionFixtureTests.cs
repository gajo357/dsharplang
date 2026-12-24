using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class PinnedGeneratedExecutionFixtureTests
{
    [Fact]
    public void ProducesTheCheckedRecipeAndBodyUsedByTheRealSqliteFeatureSuite()
    {
        const string source = """
            module DurableGenerated
            import DSharp.Hosting

            type Request { number: int }
            type Receipt { code: int }
            type Rejection { reason: string }
            interface Reader { async read(value: int): int }

            actor Worker(reader: Reader) {
                Handle(message: Request): Result<Receipt, Rejection> {
                    let value = await reader.read(message.number)
                    if value < 0 { Error(Rejection { reason = "declined" }) }
                    else { Success(Receipt { code = value }) }
                }
            }

            fn configure(config: ApplicationConfig, reader: ResourceProvider<Reader>): Unit {
                config.Bind(reader)
                config.Register<Worker>()
                ()
            }

            async fn submit(message: Request) { await Dispatch<Worker>(message) }
            """ + "\n";
        var compilation = DSharpCompiler.Compile(source, "durable-generated.ds");
        Assert.Empty(compilation.Diagnostics);
        Assert.NotNull(compilation.Startup);
        Assert.NotNull(compilation.CSharp);
        Assert.Contains("\"DurableGenerated.Worker\", \"DurableGenerated.Reader\", \"DurableGenerated.Request\"", compilation.CSharp);
        Assert.Contains("CreateActor =", compilation.CSharp);
        Assert.Contains("InvokeHandle =", compilation.CSharp);
        Assert.Matches(@"\.Dispatch<__DSharp_Record_\d+, __DSharp_Union_\d+<__DSharp_Record_\d+, __DSharp_Record_\d+>>", compilation.CSharp);
    }
}
