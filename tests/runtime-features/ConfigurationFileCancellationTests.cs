using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ConfigurationFileCancellationTests
{
    [Theory]
    [InlineData(4097)]
    [InlineData(4096)]
    public void CanceledChunkStopsTheNextReadOrProbe(int limit)
    {
        using var cancellation = new CancellationTokenSource();
        using var stream = new CancelingStream(cancellation, cancelOnProbe: false);

        var error = Assert.Throws<OperationCanceledException>(
            () => ConfigurationFileResolver.ReadBounded(stream, limit, cancellation.Token));

        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(1, stream.ChunkReads);
        Assert.Equal(0, stream.Probes);
    }

    [Fact]
    public void CancellationDuringTheEofProbePreventsReturningBytes()
    {
        using var cancellation = new CancellationTokenSource();
        using var stream = new CancelingStream(cancellation, cancelOnProbe: true);

        var error = Assert.Throws<OperationCanceledException>(
            () => ConfigurationFileResolver.ReadBounded(stream, 4096, cancellation.Token));

        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(1, stream.ChunkReads);
        Assert.Equal(1, stream.Probes);
    }

    private sealed class CancelingStream(CancellationTokenSource cancellation, bool cancelOnProbe)
        : MemoryStream(new byte[4096])
    {
        internal int ChunkReads { get; private set; }
        internal int Probes { get; private set; }

        public override int Read(Span<byte> buffer)
        {
            ChunkReads++;
            var read = base.Read(buffer);
            if (!cancelOnProbe) cancellation.Cancel();
            return read;
        }

        public override int ReadByte()
        {
            Probes++;
            var value = base.ReadByte();
            if (cancelOnProbe) cancellation.Cancel();
            return value;
        }
    }
}
