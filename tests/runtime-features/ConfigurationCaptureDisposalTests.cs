using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationCaptureDisposalTests
{
    private static readonly JsonScalarRecordSchema Settings = new([new("port", JsonRecordFieldKind.Integer)]);
    private static readonly ConfigurationEnvironmentBinding Port = new("APP_PORT", "port", ConfigurationEnvironmentFormat.Json);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RejectedCaptureKeepsItsDiagnosticWhenDisposalThrows(bool malformed)
    {
        const string path = "$[\"port\"]";
        var advances = 0;
        var disposals = 0;
        var validations = 0;
        var registration = new ConfigurationRegistration(Settings, [new("active", null)], [Port],
            validateDomain: _ => { validations++; return null; });
        var value = malformed ? "\"private-unclosed-value" : "\"private-type-mismatch\"";
        var capture = Capture(value, () => advances++, () =>
        {
            disposals++;
            throw new IOException("private-disposal-failure");
        });

        var rejected = registration.ResolveCaptured("active", capture);

        var expected = malformed
            ? new ConfigurationResolutionError(ConfigurationLayer.EnvironmentValues, null, null,
                new(ConfigurationEnvironmentProblem.InvalidValue, path))
            : new ConfigurationResolutionError(ConfigurationLayer.EnvironmentValues, null,
                new JsonScalarError(JsonScalarErrorCode.TypeMismatch, path));
        Assert.Null(rejected.Snapshot);
        Assert.Equal(expected, rejected.Error);
        Assert.DoesNotContain("private-", rejected.Error.ToString());
        Assert.Equal(1, advances);
        Assert.Equal(1, disposals);
        Assert.Equal(0, validations);
    }

    [Fact]
    public void CancellationStillWinsWhenDisposalAlsoThrows()
    {
        using var cancellation = new CancellationTokenSource();
        var advances = 0;
        var disposals = 0;
        var registration = new ConfigurationRegistration(Settings, [new("active", null)], [Port]);
        var capture = Capture("false", () => advances++, () =>
        {
            disposals++;
            cancellation.Cancel();
            throw new IOException("private-disposal-failure");
        });

        var error = Assert.Throws<OperationCanceledException>(() =>
            registration.ResolveCaptured("active", capture, cancellation.Token));

        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(1, advances);
        Assert.Equal(1, disposals);
    }

    private static IEnumerable<KeyValuePair<string, string>> Capture(string value, Action advance, Action dispose)
    {
        try
        {
            advance();
            yield return new(Port.SourceKey, value);
            advance();
            throw new IOException("private-later-capture-failure");
        }
        finally { dispose(); }
    }
}
