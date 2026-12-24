using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests;

public sealed class TargetedResultContractTests
{
    private readonly record struct Unit;
    private sealed record Answer(bool Accepted, JsonScalarRecord Payload);

    [Fact]
    public void ScalarResultContractsPreserveExactValuesAndNullability()
    {
        var integer = TargetedJsonContract<long>.Scalar("integer");
        Assert.Equal(9_007_199_254_740_993, JsonScalarCodec.DecodeInt64(integer.Encode(9_007_199_254_740_993)).Value);
        var text = TargetedJsonContract<string>.Scalar("text");
        var optional = TargetedJsonContract<string?>.Scalar("text", nullableString: true);
        Assert.Equal("null"u8.ToArray(), optional.Encode(null));
        Assert.False(text.Metadata.Matches(optional.Metadata.Bytes));
        Assert.Throws<ArgumentNullException>(() => text.Encode(null!));
        Assert.Throws<ArgumentException>(() => new TargetedIntakeRoute<long, Unit>("key", "target", "implementation",
            integer, TargetedJsonContract<Unit>.Unit("unit")));
    }

    [Fact]
    public void TaggedResultsKeepCaseAndExactRecordDescriptor()
    {
        var receipt = new JsonScalarRecordSchema([new("id", JsonRecordFieldKind.Int64)]);
        var rejection = new JsonScalarRecordSchema([new("reason", JsonRecordFieldKind.String)]);
        var contract = TargetedJsonContract<Answer>.Result("answer", receipt, rejection, answer => (answer.Accepted, answer.Payload));
        var success = JsonScalarRecord.Create(receipt, [9_007_199_254_740_993L], [true]);
        var error = JsonScalarRecord.Create(rejection, ["declined"], [true]);
        Assert.Equal("""{"case":"Success","value":{"id":9007199254740993}}"""u8.ToArray(), contract.Encode(new(true, success)));
        Assert.Equal("""{"case":"Error","value":{"reason":"declined"}}"""u8.ToArray(), contract.Encode(new(false, error)));
        Assert.Throws<ArgumentException>(() => contract.Encode(new(true, error)));
        var changed = TargetedJsonContract<Answer>.Result("answer", rejection, receipt, answer => (answer.Accepted, answer.Payload));
        Assert.False(contract.Metadata.Matches(changed.Metadata.Bytes));
    }

    [Fact]
    public void NormalizedFaultRetainsStagesAndOriginWithoutPrivateExceptionData()
    {
        var primary = new InvalidOperationException("private handler data");
        primary.Data["sensitive"] = "also private";
        var cleanup = new ArgumentException("private cleanup data");
        var origin = Guid.NewGuid();
        var report = NormalizedFaultReport.FromAttempt(new AttemptObservation<Unit>(false, default, null, primary, cleanup), origin);
        Assert.Equal(origin, report.OriginInvocationId);
        Assert.Equal("handle", report.Primary!.Classification);
        Assert.Empty(report.Primary.Diagnostic);
        Assert.Empty(report.Primary.Metadata);
        Assert.Equal("cleanup", Assert.Single(report.Cleanup).Classification);
        Assert.Empty(report.Cleanup[0].Diagnostic);
        Assert.Empty(report.Cleanup[0].Metadata);
        var cleanupOnly = NormalizedFaultReport.FromAttempt(new AttemptObservation<Unit>(true, default, null, null, cleanup), null);
        Assert.Null(cleanupOnly.Primary);
        Assert.Single(cleanupOnly.Cleanup);
        Assert.Throws<ArgumentException>(() => NormalizedFaultReport.FromAttempt(new AttemptObservation<Unit>(true, default, null, null, null), null));
    }
}
