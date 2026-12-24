using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class TargetedReceiptBoundaryTests
{
    private const string Actor = """
        module Demo
        actor Worker {
            Handle(message: Unit): Unit { () }
        }

        """;

    [Fact]
    public void TargetedDispatchReturnsAnOpaqueReceiptWithoutAnOwnershipToken()
    {
        var supported = DSharpCompiler.Compile(Actor + "async fn submit() { await Dispatch<Worker>(()) }", "receipt.ds");
        Assert.Empty(supported.Diagnostics);
        Assert.Contains("global::DSharp.Runtime.InvocationReceipt", supported.CSharp!);
        Assert.Contains("__dsharp_dispatcher.Dispatch<", supported.CSharp!);

        var rejected = DSharpCompiler.Compile(Actor + """
            async fn submit(): int {
                let receipt = await Dispatch<Worker>(())
                receipt.token
            }
            """, "receipt-token.ds");
        var failure = Assert.Single(rejected.Diagnostics);
        Assert.Equal("DS2048", failure.Code);
        Assert.Equal("Dispatch is supported only as the directly awaited inferred entry result.", failure.Message);
        Assert.Null(rejected.CSharp);
    }
}
