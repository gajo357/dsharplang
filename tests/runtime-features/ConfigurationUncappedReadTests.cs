using System.Text;
using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationUncappedReadTests
{
    [Theory]
    [InlineData(8193, 1, 4096)]
    [InlineData(3, 2, 3)]
    public void CancellationDuringDataOrEofReadWithholdsBytes(int length, int cancelOnRead, int expectedBytesRead)
    {
        using var cancellation = new CancellationTokenSource();
        using var source = new CancelingStream(length, cancelOnRead, cancellation);

        var failure = Assert.Throws<OperationCanceledException>(() =>
            ConfigurationFileResolver.ReadUnbounded(source, cancellation.Token));

        Assert.Equal(cancellation.Token, failure.CancellationToken);
        Assert.Equal(cancelOnRead, source.Reads);
        Assert.Equal(expectedBytesRead, source.Position);
        Assert.Equal(0, source.Probes);
    }

    [Fact]
    public void RegisteredUncappedFileResolvesWithAnActiveCancellableToken()
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-config-uncapped-");
        try
        {
            var path = Path.Combine(directory.FullName, "settings.json");
            var json = "\uFEFF{\"region\":\"café\"}".PadRight(8193);
            File.WriteAllBytes(path, Encoding.UTF8.GetBytes(json));
            var schema = new JsonScalarRecordSchema([new("region", JsonRecordFieldKind.String)]);
            using var cancellation = new CancellationTokenSource();
            var validations = 0;
            var registration = new ConfigurationRegistration(schema, [new("active", new(path, true))], [],
                validateDomain: _ => { validations++; return null; });

            var result = registration.ResolveCaptured("active", [], cancellation.Token);

            Assert.Null(result.Error);
            Assert.Equal("café", Assert.IsType<JsonScalarRecord>(result.Snapshot).ValueAt(0));
            Assert.Equal(1, validations);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed class CancelingStream(int length, int cancelOnRead, CancellationTokenSource cancellation)
        : MemoryStream(new byte[length])
    {
        internal int Reads { get; private set; }
        internal int Probes { get; private set; }

        public override int Read(Span<byte> buffer)
        {
            var count = base.Read(buffer);
            if (++Reads == cancelOnRead) cancellation.Cancel();
            return count;
        }

        public override int ReadByte()
        {
            Probes++;
            return base.ReadByte();
        }
    }
}
