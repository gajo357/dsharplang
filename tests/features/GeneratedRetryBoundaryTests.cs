using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class GeneratedRetryBoundaryTests
{
    [Fact]
    public void GeneratedRecipeKeepsBusinessRejectionInItsHandleResult()
    {
        var compiled = DSharpCompiler.Compile("""
            module RetryBoundary
            import DSharp.Hosting

            interface Reader { async read(): int }
            actor Worker(reader: Reader) {
                Handle(message: Unit): Result<int, string> {
                    let value = await reader.read()
                    if value < 0 { Error("declined") }
                    else { Success(value) }
                }
            }

            fn configure(config: ApplicationConfig, reader: ResourceProvider<Reader>): Unit {
                config.Bind(reader)
                config.Register<Worker>()
                ()
            }
            async fn submit() { await Dispatch<Worker>(()) }
            """, "generated-retry-boundary.ds");

        Assert.Empty(compiled.Diagnostics);
        Assert.NotNull(compiled.Startup);
        Assert.NotNull(compiled.CSharp);
        Assert.Matches(@"\.Dispatch<__DSharp_Unit, __DSharp_Union_\d+<int, string>>", compiled.CSharp);
        Assert.Matches(@"Task<__DSharp_Union_\d+<int, string>> __dsharp_handle\(__DSharp_Unit message\)", compiled.CSharp);
    }
}
