using System.Collections.Immutable;

namespace DSharp.Runtime.Http;

// Internal primitive: the caller owns the stream and must await this operation
// before disposing it. This is not an HttpContent or public resource contract.
internal static class BorrowedBodyReader
{
    internal static async Task<ImmutableArray<byte>> ReadAsync(Stream source, int maximumBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);
        if (!source.CanRead) throw new ArgumentException("The source must be readable.", nameof(source));
        cancellationToken.ThrowIfCancellationRequested();

        using var body = new MemoryStream();
        var buffer = new byte[Math.Min(maximumBytes, 8192)];
        while (true)
        {
            var remaining = maximumBytes - body.Length;
            var requested = (int)Math.Min(buffer.Length, remaining + 1);
            var count = await source.ReadAsync(buffer.AsMemory(0, requested), cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if ((uint)count > (uint)requested) throw new IOException("Invalid response stream read count.");
            if (count == 0) break;
            if (count > remaining) throw new InvalidDataException("HTTP response exceeded its configured body limit.");
            body.Write(buffer, 0, count);
        }
        return ImmutableArray.CreateRange(body.ToArray());
    }
}
