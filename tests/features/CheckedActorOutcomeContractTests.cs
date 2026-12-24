using DSharp.Compiler;
using Xunit;

namespace DSharp.Tests;

public sealed class CheckedActorOutcomeContractTests
{
    [Fact]
    public void CheckedActorsDistinguishBusinessResultAndUnitFromUnrelatedAnswers()
    {
        const string source = """
            module Outcome
            type Receipt { code: int }
            type Rejection { reason: string }
            actor Worker {
                Handle(message: Unit): Result<Receipt, Rejection> { Error(Rejection { reason = "declined" }) }
            }
            actor NoReply {
                Handle(message: Unit): Unit { () }
            }
            """;
        var valid = DSharpCompiler.Compile(source, "checked-outcomes.ds");
        Assert.Empty(valid.Diagnostics);
        Assert.Matches(@"Task<__DSharp_Union_\d+<__DSharp_Record_\d+, __DSharp_Record_\d+>> __dsharp_handle", valid.CSharp!);
        Assert.Contains("Task<__DSharp_Unit> __dsharp_handle", valid.CSharp!);

        var invalid = DSharpCompiler.Compile(source.Replace("Error(Rejection { reason = \"declined\" })", "()"), "wrong-outcome.ds");
        var failure = Assert.Single(invalid.Diagnostics);
        Assert.Equal("DS2002", failure.Code);
        Assert.Contains("Result", failure.Message);
        Assert.Contains("found Unit", failure.Message);
        Assert.Null(invalid.CSharp);
    }
}
