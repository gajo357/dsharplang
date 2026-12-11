using System.Collections.Immutable;
using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class FilesystemAttemptLifetimeTests
{
    private sealed record Reader(FileStream Stream);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnInterruptedAttemptReleasesItsExclusiveReader(bool cancel)
    {
        var directory = Directory.CreateTempSubdirectory("dsharp-filesystem-attempt-");
        try
        {
            var path = Path.Combine(directory.FullName, "document");
            var payload = "old: complete contents"u8.ToArray();
            const int prefixLength = 4;
            await File.WriteAllBytesAsync(path, payload);
            using var cancellation = new CancellationTokenSource();
            var injectedFault = new IOException("Injected handler fault after the prefix read.");

            var interrupted = await ReadWithScopeAsync(path, payload.Length, async (stream, length, token) =>
            {
                var bytes = new byte[length];
                await stream.ReadExactlyAsync(bytes.AsMemory(0, prefixLength), token);
                Assert.Equal(payload[..prefixLength], bytes[..prefixLength]);
                Assert.ThrowsAny<IOException>(() =>
                {
                    using var contender = OpenExclusiveReader(path);
                });

                if (!cancel) throw injectedFault;
                cancellation.Cancel();
                await stream.ReadExactlyAsync(bytes.AsMemory(prefixLength), token);
                return ImmutableArray.CreateRange(bytes);
            }, cancellation.Token);

            Assert.False(interrupted.HasResult);
            Assert.Null(interrupted.SetupException);
            Assert.Null(interrupted.CleanupException);
            if (cancel)
            {
                var error = Assert.IsAssignableFrom<OperationCanceledException>(interrupted.HandleException);
                Assert.Equal(cancellation.Token, error.CancellationToken);
            }
            else
            {
                Assert.Same(injectedFault, interrupted.HandleException);
            }

            var retry = await ReadWithScopeAsync(path, payload.Length, async (stream, length, token) =>
            {
                var bytes = new byte[length];
                await stream.ReadExactlyAsync(bytes, token);
                return ImmutableArray.CreateRange(bytes);
            });

            Assert.True(retry.HasResult);
            Assert.Equal(payload, retry.Result.ToArray());
            Assert.Null(retry.SetupException);
            Assert.Null(retry.HandleException);
            Assert.Null(retry.CleanupException);

            await using var verificationReader = OpenExclusiveReader(path);
            Assert.Equal(payload.Length, verificationReader.Length);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static Task<AttemptObservation<ImmutableArray<byte>>> ReadWithScopeAsync(
        string path, int length, Func<FileStream, int, CancellationToken, Task<ImmutableArray<byte>>> read,
        CancellationToken cancellationToken = default)
    {
        FileStream? stream = null;
        return ScopedAttemptExecutor.ObserveOwned<Reader, int, ImmutableArray<byte>>(length,
            async (scope, token) =>
            {
                stream = await scope.AcquireAsync(_ => ValueTask.FromResult(OpenExclusiveReader(path)),
                    owned => owned.DisposeAsync(), token);
            },
            _ => new Reader(stream ?? throw new InvalidOperationException("The reader was not acquired.")),
            (reader, byteCount, token) => read(reader.Stream, byteCount, token),
            cancellationToken);
    }

    private static FileStream OpenExclusiveReader(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.None, bufferSize: 1, useAsync: true);
}
