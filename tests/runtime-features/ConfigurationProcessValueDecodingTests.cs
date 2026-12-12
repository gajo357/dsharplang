using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationProcessValueDecodingTests
{
    private static readonly JsonScalarRecordSchema Settings = new(
        [new("port", JsonRecordFieldKind.Integer), new("region", JsonRecordFieldKind.String)]);
    private static readonly byte[] Defaults = """{"port":80,"region":"default"}"""u8.ToArray();
    private static readonly ConfigurationEnvironmentBinding Port = new("APP_PORT", "port", ConfigurationEnvironmentFormat.Json);
    private static readonly ConfigurationEnvironmentBinding Region = new("APP_REGION", "region", ConfigurationEnvironmentFormat.Text);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MalformedProcessValueStopsTheNextApprovedLookup(bool json)
    {
        var first = json ? Port : Region;
        var second = json ? Region : Port;
        var reads = new List<string>();
        var validations = 0;
        var registration = new ConfigurationRegistration(Settings, [new("active", null)], [first, second],
            defaults: Defaults, validateDomain: _ => { validations++; return null; });

        var rejected = registration.ResolveProcess("active", key =>
        {
            reads.Add(key);
            if (key == first.SourceKey) return json ? "private-malformed-json" : "\uD800private-malformed-text";
            throw new IOException("private-later-read-failure");
        });

        Assert.Null(rejected.Snapshot);
        Assert.Equal(new(ConfigurationLayer.EnvironmentValues, null, null,
            new(ConfigurationEnvironmentProblem.InvalidValue, json ? "$[\"port\"]" : "$[\"region\"]")), rejected.Error);
        Assert.DoesNotContain("private-", rejected.Error.ToString());
        Assert.Equal(first.SourceKey, Assert.Single(reads));
        Assert.Equal(0, validations);
    }

    [Fact]
    public void AbsentProcessValueStillAllowsTheNextApprovedOverride()
    {
        var reads = new List<string>();
        var registration = new ConfigurationRegistration(Settings, [new("active", null)], [Port, Region], defaults: Defaults);

        var result = registration.ResolveProcess("active", key =>
        {
            reads.Add(key);
            return key == Port.SourceKey ? null : "profile-region";
        });

        Assert.Null(result.Error);
        Assert.Equal([Port.SourceKey, Region.SourceKey], reads);
        var snapshot = Assert.IsType<JsonScalarRecord>(result.Snapshot);
        Assert.Equal(80, snapshot.ValueAt(0));
        Assert.Equal("profile-region", snapshot.ValueAt(1));
    }
}
