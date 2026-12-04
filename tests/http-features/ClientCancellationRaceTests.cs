using DSharp.HttpHosts.Generic;
using DSharp.HttpHosts.Web;
using DSharp.Runtime.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

public sealed class ClientCancellationRaceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EarlierClientCancellationRemainsUnclassifiedAfterOwnerSignals(bool web)
    {
        HttpRequestMessage? captured = null;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var observed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var terminated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        HttpMessageHandler Handler() => new DelayCancellationHandler(observed, release)
        {
            InnerHandler = new DelegateHandler(async (request, token) =>
            {
                captured = request;
                entered.TrySetResult();
                try { await Task.Delay(Timeout.InfiniteTimeSpan, token); throw new InvalidOperationException(); }
                finally { terminated.TrySetResult(); }
            })
        };
        using IHost host = web ? WebProbeHost.Create(Handler) : GenericProbeHost.Create(Handler);
        await host.StartAsync();
        try
        {
            var factory = new RecordingFactory(host.Services.GetRequiredService<IHttpClientFactory>());
            var attempt = new FactoryStatusAttempt(factory, new[] { "probe" }, "probe");
            var clock = new ManualClock();
            using var owner = new CancellationTokenSource();
            var operation = attempt.GetStatusWithinAsync(new Uri("https://invalid.example"), [], TimeSpan.FromSeconds(7), clock, owner.Token);
            try
            {
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Single(factory.Clients);
                factory.Clients.Single().CancelPendingRequests();
                await observed.Task.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.True(terminated.Task.IsCompletedSuccessfully);
                Assert.False(operation.IsCompleted);
                owner.Cancel();
            }
            finally { release.TrySetResult(); }
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.True(clock.Disposed);
            Assert.Throws<ObjectDisposedException>(() => factory.Clients.Single().CancelPendingRequests());
            Assert.NotNull(captured);
            Assert.Throws<ObjectDisposedException>(() => captured!.Content = null);
        }
        finally
        {
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await host.StopAsync(shutdown.Token);
        }
    }

    private sealed class ManualClock : TimeProvider
    {
        private ManualTimer? timer;
        internal bool Disposed => timer?.Disposed == true;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Assert.Null(timer); Assert.Equal(TimeSpan.FromSeconds(7), dueTime); Assert.Equal(Timeout.InfiniteTimeSpan, period);
            return timer = new ManualTimer();
        }
    }
    private sealed class ManualTimer : ITimer
    {
        internal bool Disposed { get; private set; }
        public bool Change(TimeSpan dueTime, TimeSpan period) => !Disposed;
        public void Dispose() => Disposed = true;
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }
    private sealed class RecordingFactory(IHttpClientFactory inner) : IHttpClientFactory
    {
        internal List<HttpClient> Clients { get; } = [];
        public HttpClient CreateClient(string name) { var client = inner.CreateClient(name); Clients.Add(client); return client; }
    }
    private sealed class DelayCancellationHandler(TaskCompletionSource observed, TaskCompletionSource release) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            try { return await base.SendAsync(request, token); }
            catch (OperationCanceledException) { observed.TrySetResult(); await release.Task; throw; }
        }
    }
    private sealed class DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken);
    }
}
