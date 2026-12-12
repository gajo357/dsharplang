using System.Collections;
using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationCaptureFailureTests
{
    private const string PrivateFixture = "private-capture-fixture";

    public enum FailurePoint { Acquire, Advance, Current, Dispose }

    [Theory]
    [InlineData(FailurePoint.Acquire, 0, 0)]
    [InlineData(FailurePoint.Advance, 2, 1)]
    [InlineData(FailurePoint.Current, 1, 1)]
    [InlineData(FailurePoint.Dispose, 2, 1)]
    public void CaptureFailureIsRedactedBeforeSnapshotPublication(FailurePoint failure, int advances, int disposals)
    {
        var schema = new JsonScalarRecordSchema([new("region", JsonRecordFieldKind.String)]);
        var capture = new FailingCapture(failure);
        var validations = 0;

        var result = ConfigurationEnvironmentResolver.Resolve(schema,
            [new("APP_REGION", "region", ConfigurationEnvironmentFormat.Text)], capture,
            defaults: """{"region":"fallback"}"""u8.ToArray(),
            validateDomain: _ => { validations++; return null; });

        Assert.Null(result.Snapshot);
        Assert.Equal(new(ConfigurationLayer.EnvironmentValues, null, null,
            new(ConfigurationEnvironmentProblem.ReadFailed, "$")), result.Error);
        Assert.DoesNotContain(PrivateFixture, result.Error.ToString());
        Assert.Equal(0, validations);
        Assert.Equal(1, capture.Acquisitions);
        Assert.Equal(advances, capture.Advances);
        Assert.Equal(disposals, capture.Disposals);
    }

    private sealed class FailingCapture(FailurePoint failure)
        : IEnumerable<KeyValuePair<string, string>>, IEnumerator<KeyValuePair<string, string>>
    {
        internal int Acquisitions { get; private set; }
        internal int Advances { get; private set; }
        internal int Disposals { get; private set; }

        public IEnumerator<KeyValuePair<string, string>> GetEnumerator()
        {
            Acquisitions++;
            if (failure == FailurePoint.Acquire) throw new IOException(PrivateFixture);
            return this;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public bool MoveNext()
        {
            Advances++;
            if (failure == FailurePoint.Advance && Advances == 2) throw new IOException(PrivateFixture);
            return Advances == 1;
        }

        public KeyValuePair<string, string> Current => failure == FailurePoint.Current
            ? throw new IOException(PrivateFixture) : new("APP_REGION", PrivateFixture);

        object IEnumerator.Current => Current;
        public void Reset() => throw new NotSupportedException();

        public void Dispose()
        {
            Disposals++;
            if (failure == FailurePoint.Dispose) throw new IOException(PrivateFixture);
        }
    }
}
