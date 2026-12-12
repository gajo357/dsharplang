using System.Collections;
using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationRegisteredCaptureTests
{
    private static readonly JsonScalarRecordSchema PortSchema = new([new("port", JsonRecordFieldKind.Integer)]);
    private static readonly byte[] PortDefaults = """{"port":80}"""u8.ToArray();

    [Fact]
    public void RegisteredCaptureUsesSelectedFilesWithoutReadingTheProcess()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-registered-capture-");
        var key = "DSHARP_CAPTURE_" + Guid.NewGuid().ToString("N");
        try
        {
            var basePath = Path.Combine(directory.FullName, "base.json");
            var profilePath = Path.Combine(directory.FullName, "profile.json");
            File.WriteAllText(basePath, """{"region":"base-region"}""");
            File.WriteAllText(profilePath, """{"port":81,"mode":"profile-mode"}""");
            Environment.SetEnvironmentVariable(key, "99");
            var schema = new JsonScalarRecordSchema([
                new("port", JsonRecordFieldKind.Integer), new("region", JsonRecordFieldKind.String),
                new("mode", JsonRecordFieldKind.String)]);
            var validations = 0;
            var registration = new ConfigurationRegistration(schema, [new("active", new(profilePath, true))],
                [new(key, "port", ConfigurationEnvironmentFormat.Json)], new(basePath, true),
                """{"port":80,"region":"default","mode":"default"}"""u8.ToArray(),
                _ => { validations++; return null; });

            var captured = registration.ResolveCaptured("active", [new(key, "82")]);
            Assert.Null(captured.Error);
            var settings = Assert.IsType<JsonScalarRecord>(captured.Snapshot);
            Assert.Equal(82, settings.ValueAt(0));
            Assert.Equal("base-region", settings.ValueAt(1));
            Assert.Equal("profile-mode", settings.ValueAt(2));

            var absent = registration.ResolveCaptured("active", []);
            Assert.Null(absent.Error);
            Assert.Equal(81, Assert.IsType<JsonScalarRecord>(absent.Snapshot).ValueAt(0));
            Assert.Equal(2, validations);
        }
        finally
        {
            Environment.SetEnvironmentVariable(key, null);
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void ProfileAndKeyRejectionsPrecedeValidation()
    {
        var validations = 0;
        var registration = new ConfigurationRegistration(PortSchema, [new("active", null)],
            [new("APP_PORT", "port", ConfigurationEnvironmentFormat.Json)], defaults: PortDefaults,
            validateDomain: _ => { validations++; return null; });
        var capture = new CountingCapture();

        var unknownProfile = registration.ResolveCaptured("unknown", capture);
        Assert.Null(unknownProfile.Snapshot);
        Assert.Equal(new(ConfigurationLayer.EnvironmentJson, null, null,
            ProfileProblem: ConfigurationProfileProblem.UnknownSelection), unknownProfile.Error);
        Assert.Equal(0, capture.Acquisitions);

        var unknownKey = registration.ResolveCaptured("active", capture);
        Assert.Null(unknownKey.Snapshot);
        Assert.Equal(new(ConfigurationLayer.EnvironmentValues, null, null,
            new(ConfigurationEnvironmentProblem.UnknownKey, "$")), unknownKey.Error);
        Assert.DoesNotContain("private-captured", unknownKey.Error.ToString());
        Assert.Equal(1, capture.Acquisitions);
        Assert.Equal(0, validations);
    }

    [Fact]
    public void CallerCancellationDuringCaptureDisposesBeforeReturning()
    {
        var validations = 0;
        var registration = new ConfigurationRegistration(PortSchema, [new("active", null)],
            [new("APP_PORT", "port", ConfigurationEnvironmentFormat.Json)], defaults: PortDefaults,
            validateDomain: _ => { validations++; return null; });
        using var cancellation = new CancellationTokenSource();
        var capture = new CancelingCapture(cancellation);

        var error = Assert.Throws<OperationCanceledException>(
            () => registration.ResolveCaptured("active", capture, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(1, capture.Advances);
        Assert.Equal(0, capture.Reads);
        Assert.Equal(1, capture.Disposals);
        Assert.Equal(0, validations);
    }

    private sealed class CountingCapture : IEnumerable<KeyValuePair<string, string>>
    {
        private static readonly IEnumerable<KeyValuePair<string, string>> Values =
            new KeyValuePair<string, string>[] { new("private-captured-key", "private-captured-value") };

        internal int Acquisitions { get; private set; }

        public IEnumerator<KeyValuePair<string, string>> GetEnumerator()
        {
            Acquisitions++;
            return Values.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class CancelingCapture(CancellationTokenSource cancellation)
        : IEnumerable<KeyValuePair<string, string>>, IEnumerator<KeyValuePair<string, string>>
    {
        internal int Advances { get; private set; }
        internal int Reads { get; private set; }
        internal int Disposals { get; private set; }

        public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => this;
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public bool MoveNext()
        {
            Advances++;
            cancellation.Cancel();
            return true;
        }

        public KeyValuePair<string, string> Current
        {
            get { Reads++; return new("APP_PORT", "82"); }
        }

        object IEnumerator.Current => Current;
        public void Reset() => throw new NotSupportedException();

        public void Dispose()
        {
            Disposals++;
            throw new IOException("private fixture cleanup details");
        }
    }
}
