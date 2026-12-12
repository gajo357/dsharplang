using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationCancellationTests
{
    private static readonly JsonScalarRecordSchema Settings = new(
    [
        new("port", JsonRecordFieldKind.Integer),
        new("region", JsonRecordFieldKind.String)
    ]);
    private static readonly ConfigurationEnvironmentBinding Port = new("APP_PORT", "port", ConfigurationEnvironmentFormat.Json);
    private static readonly ConfigurationEnvironmentBinding Region = new("APP_REGION", "region", ConfigurationEnvironmentFormat.Text);
    private static readonly byte[] Defaults = """{"port":80,"region":"default"}"""u8.ToArray();

    [Fact]
    public void AlreadyCancelledResolutionDoesNotAcquireSourcesOrValidate()
    {
        var reads = 0;
        var validations = 0;
        var registration = new ConfigurationRegistration(Settings, [new("active", null)], [Port],
            new("fixture-relative-path.json", true), Defaults,
            _ => { validations++; return null; });
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var error = Assert.Throws<OperationCanceledException>(() => registration.ResolveProcess("active",
            _ => { reads++; return "83"; }, cancellation.Token));

        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(0, reads);
        Assert.Equal(0, validations);
    }

    [Fact]
    public void CancellationDuringAnApprovedReadStopsLaterReadsAndOmitsCallbackValues()
    {
        var registration = new ConfigurationRegistration(Settings, [new("active", null)], [Port, Region], defaults: Defaults);

        foreach (var throwAfterCancellation in new[] { false, true })
        {
            using var cancellation = new CancellationTokenSource();
            var reads = new List<string>();
            var error = Assert.Throws<OperationCanceledException>(() => registration.ResolveProcess("active", key =>
            {
                reads.Add(key);
                cancellation.Cancel();
                if (throwAfterCancellation) throw new IOException("private-fixture-value");
                return "private-fixture-value";
            }, cancellation.Token));

            Assert.Equal(cancellation.Token, error.CancellationToken);
            Assert.Equal("APP_PORT", Assert.Single(reads));
            Assert.DoesNotContain("private-fixture-value", error.Message);
        }

        var unrelated = registration.ResolveProcess("active", _ => throw new OperationCanceledException("private-fixture-value"));
        Assert.Null(unrelated.Snapshot);
        Assert.Equal(new(ConfigurationLayer.EnvironmentValues, null, null,
            new(ConfigurationEnvironmentProblem.ReadFailed, "$[\"port\"]")), unrelated.Error);
    }

    [Fact]
    public void CancellationInDomainValidationPreventsSnapshotAndAllowsFreshResolution()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-cancellation-");
        try
        {
            var profilePath = Path.Combine(directory.FullName, "registered.json");
            File.WriteAllText(profilePath, """{"region":"profile"}""");
            using var cancellation = new CancellationTokenSource();
            var validations = 0;
            var registration = new ConfigurationRegistration(Settings, [new("active", new(profilePath, true))], [Port],
                defaults: Defaults, validateDomain: candidate =>
                {
                    Assert.Equal(83, candidate.ValueAt(0));
                    Assert.Equal("profile", candidate.ValueAt(1));
                    if (++validations == 1) cancellation.Cancel();
                    return null;
                });

            var error = Assert.Throws<OperationCanceledException>(() =>
                registration.ResolveProcess("active", _ => "83", cancellation.Token));
            Assert.Equal(cancellation.Token, error.CancellationToken);
            Assert.Equal(1, validations);

            var retry = registration.ResolveProcess("active", _ => "83");
            Assert.Null(retry.Error);
            var snapshot = Assert.IsType<JsonScalarRecord>(retry.Snapshot);
            Assert.Equal(83, snapshot.ValueAt(0));
            Assert.Equal("profile", snapshot.ValueAt(1));
            Assert.Equal(2, validations);

            var validatorFailure = ConfigurationFileResolver.Resolve(Settings, defaults: Defaults,
                validateDomain: _ => throw new OperationCanceledException("private-fixture-value"));
            Assert.Null(validatorFailure.Snapshot);
            Assert.Equal(new(null, null, null, DomainError: new(ConfigurationDomainProblem.ValidatorFailed, "$")),
                validatorFailure.Error);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
