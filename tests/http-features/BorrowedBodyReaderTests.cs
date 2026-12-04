using DSharp.Runtime.Http;
using Xunit;

public sealed class BorrowedBodyReaderTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(3, 3)]
    [InlineData(8193, 8193)]
    public async Task EmptyAndExactLimitAreCopiedWithoutTakingOwnership(int length, int limit)
    {
        var payload = Enumerable.Range(0, length).Select(i => (byte)(i % 251)).ToArray();
        var expected = payload.ToArray();
        var stream = new TrackingStream(payload);
        await using (stream)
        {
            var value = await BorrowedBodyReader.ReadAsync(stream, limit, CancellationToken.None);
            Assert.Equal(0, stream.Disposals);
            Assert.Equal(expected, value.ToArray());
            if (payload.Length > 0) payload[0] ^= 0xff;
            Assert.Equal(expected, value.ToArray());
            Assert.True(stream.MaxRequested <= 8192);
        }
        Assert.Equal(1, stream.Disposals);
    }

    [Fact]
    public async Task OneExtraByteRejectsWithoutReturningATruncatedSuccess()
    {
        var stream = new TrackingStream(new byte[] { 1, 2, 3, 4 });
        await using (stream)
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => BorrowedBodyReader.ReadAsync(stream, 3, CancellationToken.None));
            Assert.Equal(4, stream.BytesRead);
            Assert.Equal(0, stream.Disposals);
        }
        Assert.Equal(1, stream.Disposals);
    }

    [Fact]
    public async Task InvalidLimitAndAlreadyCancelledTokenDoNotReadOrDispose()
    {
        var stream = new TrackingStream(new byte[] { 1 });
        await using (stream)
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => BorrowedBodyReader.ReadAsync(stream, 0, CancellationToken.None));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => BorrowedBodyReader.ReadAsync(stream, -1, CancellationToken.None));
            using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => BorrowedBodyReader.ReadAsync(stream, 1, cancellation.Token));
            Assert.Equal(0, stream.Reads); Assert.Equal(0, stream.Disposals);
        }
        Assert.Equal(1, stream.Disposals);
    }

    [Fact]
    public async Task NullAndUnreadableSourcesFailBeforeReading()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => BorrowedBodyReader.ReadAsync(null!, 1, CancellationToken.None));
        var stream = new TrackingStream(new byte[] { 1 });
        stream.Dispose();
        await Assert.ThrowsAsync<ArgumentException>(() => BorrowedBodyReader.ReadAsync(stream, 1, CancellationToken.None));
        Assert.Equal(0, stream.Reads); Assert.Equal(1, stream.Disposals);
    }

    [Fact]
    public async Task InvalidReadCountFailsWithoutTakingOwnership()
    {
        var stream = new TrackingStream(new byte[] { 1 }, "bad-count");
        await using (stream)
        {
            await Assert.ThrowsAsync<IOException>(() => BorrowedBodyReader.ReadAsync(stream, 1, CancellationToken.None));
            Assert.Equal(0, stream.Disposals);
        }
        Assert.Equal(1, stream.Disposals);
    }

    [Fact]
    public async Task ReadFaultPreservesOwnerCleanup()
    {
        var stream = new TrackingStream(new byte[] { 1 }, "fault");
        await using (stream)
        {
            await Assert.ThrowsAsync<IOException>(() => BorrowedBodyReader.ReadAsync(stream, 1, CancellationToken.None));
            Assert.Equal(0, stream.Disposals);
        }
        Assert.Equal(1, stream.Disposals);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationWaitsForControlledReadTerminationBeforeOwnerCleanup(bool ignoreCancellation)
    {
        var stream = new TrackingStream(new byte[] { 1 }, ignoreCancellation ? "ignore" : "cooperate");
        await using (stream)
        {
            using var cancellation = new CancellationTokenSource();
            var read = BorrowedBodyReader.ReadAsync(stream, 1, cancellation.Token);
            try
            {
                await stream.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10)); cancellation.Cancel();
                await stream.CancelObserved.Task.WaitAsync(TimeSpan.FromSeconds(10));
                if (ignoreCancellation)
                {
                    Assert.False(read.IsCompleted); Assert.False(stream.Terminated.Task.IsCompleted);
                    Assert.Equal(0, stream.Disposals);
                }
            }
            finally { stream.Release.TrySetResult(); }
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.True(stream.Terminated.Task.IsCompletedSuccessfully);
            Assert.Equal(0, stream.Disposals);
        }
        Assert.Equal(1, stream.Disposals);
    }

    private sealed class TrackingStream(byte[] payload, string mode = "normal") : Stream
    {
        private readonly MemoryStream inner = new(payload, false);
        internal int Disposals { get; private set; }
        internal int Reads { get; private set; }
        internal int BytesRead { get; private set; }
        internal int MaxRequested { get; private set; }
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource CancelObserved { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Terminated { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Reads++; MaxRequested = Math.Max(MaxRequested, buffer.Length);
            if (mode == "fault") throw new IOException("controlled read failure");
            if (mode == "bad-count") return buffer.Length + 1;
            if (mode is "cooperate" or "ignore")
            {
                var pending = mode == "cooperate" ? Release.Task.WaitAsync(cancellationToken) : Release.Task;
                using var registration = cancellationToken.Register(() => CancelObserved.TrySetResult());
                Entered.TrySetResult();
                try { await pending; }
                finally { Terminated.TrySetResult(); }
            }
            var count = await inner.ReadAsync(buffer, CancellationToken.None);
            BytesRead += count;
            return count;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { Disposals++; inner.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
