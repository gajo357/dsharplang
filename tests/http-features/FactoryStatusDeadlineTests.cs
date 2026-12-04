using System.Net;
using DSharp.HttpHosts.Generic;
using DSharp.HttpHosts.Web;
using DSharp.Runtime.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

public sealed class FactoryStatusDeadlineTests
{
    [Theory]
    [InlineData(false, false, true, AttemptCancellation.Deadline)]
    [InlineData(false, true, false, AttemptCancellation.Owner)]
    [InlineData(false, true, true, AttemptCancellation.Owner)]
    [InlineData(true, false, true, AttemptCancellation.Deadline)]
    [InlineData(true, true, false, AttemptCancellation.Owner)]
    [InlineData(true, true, true, AttemptCancellation.Owner)]
    internal async Task SignalsRemainDistinctAndWaitForSendTermination(bool web, bool cancelOwner, bool expireDeadline, AttemptCancellation expected)
    {
        HttpRequestMessage? request = null;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var observed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var terminated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        HttpMessageHandler Handler() => new DelegateHandler(async (message, token) =>
        {
            request = message;
            using var registration = token.Register(() => observed.TrySetResult());
            entered.TrySetResult();
            try { await release.Task; token.ThrowIfCancellationRequested(); throw new InvalidOperationException(); }
            finally { terminated.TrySetResult(); }
        });
        using IHost host = web ? WebProbeHost.Create(Handler) : GenericProbeHost.Create(Handler);
        await host.StartAsync();
        try
        {
            var factory = new RecordingFactory(host.Services.GetRequiredService<IHttpClientFactory>());
            var attempt = new FactoryStatusAttempt(factory, new[] { "probe" }, "probe");
            var clock = new ManualClock();
            using var owner = new CancellationTokenSource();
            var operation = attempt.GetStatusWithinAsync(new Uri("https://invalid.example"), [new("X-Context", "value")], TimeSpan.FromSeconds(7), clock, owner.Token);
            try
            {
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Equal(TimeSpan.FromSeconds(7), clock.Due);
                if (expireDeadline) clock.Fire();
                if (cancelOwner) owner.Cancel();
                await observed.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.False(operation.IsCompleted); Assert.False(terminated.Task.IsCompleted);
            }
            finally { release.TrySetResult(); }
            var result = await operation.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Null(result.Status); Assert.Equal(expected, result.Cancellation);
            Assert.True(terminated.Task.IsCompletedSuccessfully); Assert.True(clock.Disposed);
            Assert.Single(factory.Clients);
            Assert.Throws<ObjectDisposedException>(() => factory.Clients.Single().CancelPendingRequests());
            Assert.NotNull(request);
            Assert.Throws<ObjectDisposedException>(() => request!.Content = null);
        }
        finally
        {
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await host.StopAsync(shutdown.Token);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SuccessfulStatusDisposesDeadlineTimer(bool web)
    {
        using IHost host = web
            ? WebProbeHost.Create(() => new DelegateHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Accepted))))
            : GenericProbeHost.Create(() => new DelegateHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Accepted))));
        await host.StartAsync();
        try
        {
            var factory = new RecordingFactory(host.Services.GetRequiredService<IHttpClientFactory>());
            var attempt = new FactoryStatusAttempt(factory, new[] { "probe" }, "probe");
            var clock = new ManualClock();
            var result = await attempt.GetStatusWithinAsync(new Uri("https://invalid.example"), [], TimeSpan.FromSeconds(7), clock, CancellationToken.None);
            Assert.Equal(202, result.Status); Assert.Equal(AttemptCancellation.None, result.Cancellation);
            Assert.True(clock.Disposed); Assert.Single(factory.Clients);
            Assert.Throws<ObjectDisposedException>(() => factory.Clients.Single().CancelPendingRequests());
        }
        finally
        {
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await host.StopAsync(shutdown.Token);
        }
    }

    [Fact]
    public async Task UnrelatedCancellationIsNotMisclassified()
    {
        using var handler = new DelegateHandler((_, _) => throw new OperationCanceledException("unrelated"));
        var factory = new RecordingFactory(new DelegateFactory(() => new HttpClient(handler, false)));
        var attempt = new FactoryStatusAttempt(factory, new[] { "probe" }, "probe");
        var clock = new ManualClock();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => attempt.GetStatusWithinAsync(new Uri("https://invalid.example"), [], TimeSpan.FromSeconds(7), clock, CancellationToken.None));
        Assert.True(clock.Disposed); Assert.Single(factory.Clients);
        Assert.Throws<ObjectDisposedException>(() => factory.Clients.Single().CancelPendingRequests());
    }

    [Fact]
    public async Task InvalidDeadlinesDoNotAcquireAClient()
    {
        var factory = new RecordingFactory(new DelegateFactory(() => throw new InvalidOperationException("must not acquire")));
        var attempt = new FactoryStatusAttempt(factory, new[] { "probe" }, "probe");
        var uri = new Uri("https://invalid.example");
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => attempt.GetStatusWithinAsync(uri, [], TimeSpan.Zero, new ManualClock(), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => attempt.GetStatusWithinAsync(uri, [], TimeSpan.FromMilliseconds(-1), new ManualClock(), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => attempt.GetStatusWithinAsync(uri, [], TimeSpan.FromMilliseconds(uint.MaxValue), new ManualClock(), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => attempt.GetStatusWithinAsync(uri, [], TimeSpan.FromSeconds(1), null!, CancellationToken.None));
        Assert.Empty(factory.Clients);
    }

    private sealed class ManualClock : TimeProvider
    {
        private ManualTimer? timer;
        internal TimeSpan Due { get; private set; }
        internal bool Disposed => timer?.Disposed == true;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Assert.Null(timer); Assert.Equal(Timeout.InfiniteTimeSpan, period);
            Due = dueTime;
            return timer = new ManualTimer(callback, state);
        }
        internal void Fire() { Assert.NotNull(timer); timer!.Fire(); }
    }
    private sealed class ManualTimer(TimerCallback callback, object? state) : ITimer
    {
        internal bool Disposed { get; private set; }
        public bool Change(TimeSpan dueTime, TimeSpan period) => !Disposed;
        public void Dispose() => Disposed = true;
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        internal void Fire() { Assert.False(Disposed); callback(state); }
    }
    private sealed class RecordingFactory(IHttpClientFactory inner) : IHttpClientFactory
    {
        internal List<HttpClient> Clients { get; } = [];
        public HttpClient CreateClient(string name) { var client = inner.CreateClient(name); Clients.Add(client); return client; }
    }
    private sealed class DelegateFactory(Func<HttpClient> create) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => create();
    }
    private sealed class DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken);
    }
}
