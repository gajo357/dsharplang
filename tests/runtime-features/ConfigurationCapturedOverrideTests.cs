using System.Collections;
using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationCapturedOverrideTests
{
    private static readonly JsonScalarRecordSchema Service = new(
        [new("limit", JsonRecordFieldKind.Integer), new("label", JsonRecordFieldKind.String)]);
    private static readonly JsonScalarRecordSchema Settings = new(
        [new("port", JsonRecordFieldKind.Integer), new("service", JsonRecordFieldKind.Record, NestedSchema: Service)]);
    private static readonly byte[] Defaults = """{"port":80,"service":{"limit":5,"label":"default"}}"""u8.ToArray();
    private static readonly ConfigurationEnvironmentBinding Port = new("APP_PORT", "port", ConfigurationEnvironmentFormat.Json);
    private static readonly ConfigurationEnvironmentBinding ServiceObject = new("APP_SERVICE", "service", ConfigurationEnvironmentFormat.Json);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TypedCaptureFailureStopsAndDisposes(bool nested)
    {
        var (binding, input, code, path) = nested
            ? (ServiceObject, """{"private-field":"private-value"}""", JsonScalarErrorCode.UnknownField, "$[\"service\"]")
            : (Port, "\"private-invalid-port\"", JsonScalarErrorCode.TypeMismatch, "$[\"port\"]");
        var validations = 0;
        var registration = new ConfigurationRegistration(Settings, [new("active", null)], [binding],
            defaults: Defaults, validateDomain: _ => { validations++; return null; });
        var capture = new Capture(new(binding.SourceKey, input));

        var rejected = registration.ResolveCaptured("active", capture);

        Assert.Null(rejected.Snapshot);
        Assert.Equal(new(ConfigurationLayer.EnvironmentValues, null, new JsonScalarError(code, path)), rejected.Error);
        Assert.DoesNotContain("private-", rejected.Error.ToString());
        Assert.Equal(1, capture.Advances);
        Assert.Equal(1, capture.Disposals);
        Assert.Equal(0, validations);
    }

    [Fact]
    public void CancelingDuringDisposalWithholdsTheResultOfAnInvalidCapture()
    {
        using var cancellation = new CancellationTokenSource();
        var registration = new ConfigurationRegistration(Settings, [new("active", null)], [Port], defaults: Defaults);
        var capture = new Capture(new(Port.SourceKey, "false"), cancellation.Cancel);

        var error = Assert.Throws<OperationCanceledException>(() =>
            registration.ResolveCaptured("active", capture, cancellation.Token));

        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(1, capture.Advances);
        Assert.Equal(1, capture.Disposals);
    }

    [Fact]
    public void PartialCapturedRecordAndLaterValueReachTheSameSnapshot()
    {
        var registration = new ConfigurationRegistration(Settings, [new("active", null)], [ServiceObject, Port], defaults: Defaults);
        var result = registration.ResolveCaptured("active",
            [new(ServiceObject.SourceKey, """{"limit":8}"""), new(Port.SourceKey, "82")]);

        Assert.Null(result.Error);
        var snapshot = Assert.IsType<JsonScalarRecord>(result.Snapshot);
        Assert.Equal(82, snapshot.ValueAt(0));
        var service = Assert.IsType<JsonScalarRecord>(snapshot.ValueAt(1));
        Assert.Equal(8, service.ValueAt(0));
        Assert.Equal("default", service.ValueAt(1));
    }

    private sealed class Capture(KeyValuePair<string, string> first, Action? onDispose = null)
        : IEnumerable<KeyValuePair<string, string>>, IEnumerator<KeyValuePair<string, string>>
    {
        internal int Advances { get; private set; }
        internal int Disposals { get; private set; }

        public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => this;
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public bool MoveNext()
        {
            if (++Advances == 1) return true;
            throw new IOException("private-later-capture-failure");
        }

        public KeyValuePair<string, string> Current => first;
        object IEnumerator.Current => Current;
        public void Reset() => throw new NotSupportedException();

        public void Dispose()
        {
            Disposals++;
            onDispose?.Invoke();
        }
    }
}
