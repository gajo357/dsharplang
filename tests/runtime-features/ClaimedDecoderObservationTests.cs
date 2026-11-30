using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ClaimedDecoderObservationTests
{
    private sealed class Actor;
    private sealed class Scope : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task DecoderFaultsAreObservedBeforeAnyAttemptWork()
    {
        var store = new VolatileTargetedStore(TimeSpan.FromMinutes(1));
        store.InitializeClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        for (var variant = 0; variant < 3; variant++)
        {
            var id = Guid.NewGuid();
            var key = $"decode-{variant}";
            var request = new TargetedRequest("app", key, TargetedOperation.Dispatch, "target", [7], [1], []);
            Assert.Equal(TargetedAcceptKind.Created, store.Accept(request, id, "selected").Kind);
            var attempt = new ClaimedAttempt(store.Claim("app", key, id, Guid.NewGuid(), Guid.NewGuid(), TimeSpan.FromSeconds(30)));
            var failure = new InvalidOperationException($"decode-{variant}");
            var decoded = 0; var acquired = 0; var constructed = 0; var handled = 0;
            byte Decode(TargetedRecord record)
            {
                decoded++;
                Assert.Equal(id, record.InvocationId);
                throw failure;
            }
            Task<AttemptObservation<int>> Start(string selection) => variant switch
            {
                0 => attempt.Observe<Scope, Actor, byte, int>(selection, Decode,
                    _ => { acquired++; return ValueTask.FromResult(new Scope()); },
                    _ => { constructed++; return new Actor(); },
                    (_, _, _) => { handled++; return Task.FromResult(1); }),
                1 => attempt.ObserveOwned<Actor, byte, int>(selection, Decode,
                    (_, _) => { acquired++; return ValueTask.CompletedTask; },
                    _ => { constructed++; return new Actor(); },
                    (_, _, _) => { handled++; return Task.FromResult(1); }),
                _ => attempt.ObserveOwnedWithContext<Actor, byte, int>(selection, Decode,
                    (_, _, _) => { acquired++; return ValueTask.CompletedTask; },
                    (_, _) => { constructed++; return new Actor(); },
                    (_, _, _) => { handled++; return Task.FromResult(1); })
            };

            Assert.Throws<InvalidOperationException>(() => { _ = Start("other"); });
            Assert.Equal(0, decoded);
            var observed = await Start("selected");
            Assert.False(observed.HasResult);
            Assert.Same(failure, observed.SetupException);
            Assert.Null(observed.HandleException);
            Assert.Null(observed.CleanupException);
            Assert.Throws<InvalidOperationException>(() => observed.Result);
            Assert.Throws<InvalidOperationException>(() => { _ = Start("selected"); });
            Assert.Equal(1, decoded);
            Assert.Equal(0, acquired);
            Assert.Equal(0, constructed);
            Assert.Equal(0, handled);
        }
    }
}
