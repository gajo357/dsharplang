using System.Net;
using DSharp.HttpHosts.Generic;
using DSharp.HttpHosts.Web;
using DSharp.Runtime.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

public sealed class FactoryStatusAttemptTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BothHostsAcquirePerOperationAndDisposeUnreadResponses(bool web)
    {
        var streams = new List<ObservedStream>();
        var contents = new List<ObservedContent>();
        var requests = new List<HttpRequestMessage>();
        var responses = new List<HttpResponseMessage>();
        using IHost host = web
            ? WebProbeHost.Create(() => new DelegateHandler((request, _) => Reply(request)))
            : GenericProbeHost.Create(() => new DelegateHandler((request, _) => Reply(request)));
        Task<HttpResponseMessage> Reply(HttpRequestMessage request)
        {
            requests.Add(request);
            var stream = new ObservedStream(); streams.Add(stream);
            var content = new ObservedContent(stream); contents.Add(content);
            var response = new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = content };
            responses.Add(response);
            return Task.FromResult(response);
        }
        await host.StartAsync();
        try
        {
            var factory = new RecordingFactory(host.Services.GetRequiredService<IHttpClientFactory>());
            var configured = new List<string> { "probe" };
            var attempt = new FactoryStatusAttempt(factory, configured, "probe");
            configured.Clear();
            Assert.Equal(400, await attempt.GetStatusAsync(new Uri("https://invalid.example/first"), CancellationToken.None));
            Assert.Equal(400, await attempt.GetStatusAsync(new Uri("https://invalid.example/second"), CancellationToken.None));
            Assert.Equal(new[] { "probe", "probe" }, factory.Names);
            Assert.Equal(2, requests.Count); Assert.Equal(2, responses.Count);
            Assert.Equal(2, contents.Count); Assert.Equal(2, streams.Count);
            Assert.All(factory.Clients, client => Assert.Throws<ObjectDisposedException>(() => client.CancelPendingRequests()));
            Assert.All(responses, response => Assert.Throws<ObjectDisposedException>(() => response.Content = null));
            Assert.All(contents, content => Assert.Equal(1, content.Disposals));
            Assert.All(streams, stream => Assert.Equal(1, stream.Disposals));
            Assert.All(requests, request => Assert.Throws<ObjectDisposedException>(() => request.Content = null));
        }
        finally { await host.StopAsync(); }
    }

    [Fact]
    public async Task InvalidConfigurationAndArgumentsNeverAcquireAClient()
    {
        var factory = new RecordingFactory(new NeverFactory());
        Assert.Throws<ArgumentException>(() => new FactoryStatusAttempt(factory, Array.Empty<string>(), "probe"));
        Assert.Throws<ArgumentException>(() => new FactoryStatusAttempt(factory, new[] { "probe" }, "other"));
        Assert.Throws<ArgumentException>(() => new FactoryStatusAttempt(factory, new[] { "probe", "probe" }, "probe"));
        var attempt = new FactoryStatusAttempt(factory, new[] { "probe" }, "probe");
        await Assert.ThrowsAsync<ArgumentException>(() => attempt.GetStatusAsync(new Uri("relative", UriKind.Relative), CancellationToken.None));
        Assert.Empty(factory.Names);
    }

    [Fact]
    public async Task SendFaultDisposesTheAcquiredClientAndRequest()
    {
        HttpRequestMessage? captured = null;
        using var handler = new DelegateHandler((request, _) => { captured = request; throw new IOException("controlled"); });
        var factory = new RecordingFactory(new DelegateFactory(() => new HttpClient(handler, false)));
        var attempt = new FactoryStatusAttempt(factory, new[] { "probe" }, "probe");
        await Assert.ThrowsAsync<IOException>(() => attempt.GetStatusAsync(new Uri("https://invalid.example"), CancellationToken.None));
        Assert.Single(factory.Clients);
        Assert.Throws<ObjectDisposedException>(() => factory.Clients[0].CancelPendingRequests());
        Assert.NotNull(captured);
        Assert.Throws<ObjectDisposedException>(() => captured!.Content = null);
    }

    [Fact]
    public async Task SendCancellationWaitsForTerminationAndDisposesAcquiredObjects()
    {
        HttpRequestMessage? captured = null;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var terminated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var handler = new DelegateHandler(async (request, token) =>
        {
            captured = request; entered.TrySetResult();
            try { await Task.Delay(Timeout.InfiniteTimeSpan, token); throw new InvalidOperationException(); }
            finally { terminated.TrySetResult(); }
        });
        var factory = new RecordingFactory(new DelegateFactory(() => new HttpClient(handler, false)));
        var attempt = new FactoryStatusAttempt(factory, new[] { "probe" }, "probe");
        using var cancellation = new CancellationTokenSource();
        var operation = attempt.GetStatusAsync(new Uri("https://invalid.example"), cancellation.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10)); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.True(terminated.Task.IsCompletedSuccessfully);
        Assert.Single(factory.Clients);
        Assert.Throws<ObjectDisposedException>(() => factory.Clients[0].CancelPendingRequests());
        Assert.NotNull(captured);
        Assert.Throws<ObjectDisposedException>(() => captured!.Content = null);
    }

    [Fact]
    public async Task CancellationDoesNotCompleteBeforeAnUncooperativeSendTerminates()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var observed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var terminated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var handler = new DelegateHandler(async (_, token) =>
        {
            using var registration = token.Register(() => observed.TrySetResult());
            entered.TrySetResult();
            try { await release.Task; token.ThrowIfCancellationRequested(); throw new InvalidOperationException(); }
            finally { terminated.TrySetResult(); }
        });
        var factory = new RecordingFactory(new DelegateFactory(() => new HttpClient(handler, false)));
        var attempt = new FactoryStatusAttempt(factory, new[] { "probe" }, "probe");
        using var cancellation = new CancellationTokenSource();
        var operation = attempt.GetStatusAsync(new Uri("https://invalid.example"), cancellation.Token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10)); cancellation.Cancel();
            await observed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(operation.IsCompleted); Assert.False(terminated.Task.IsCompleted);
        }
        finally { release.TrySetResult(); }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.True(terminated.Task.IsCompletedSuccessfully);
        Assert.Throws<ObjectDisposedException>(() => factory.Clients[0].CancelPendingRequests());
    }

    private sealed class RecordingFactory(IHttpClientFactory inner) : IHttpClientFactory
    {
        internal List<string> Names { get; } = [];
        internal List<HttpClient> Clients { get; } = [];
        public HttpClient CreateClient(string name) { Names.Add(name); var client = inner.CreateClient(name); Clients.Add(client); return client; }
    }
    private sealed class NeverFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => throw new InvalidOperationException("must not acquire");
    }
    private sealed class DelegateFactory(Func<HttpClient> create) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => create();
    }
    private sealed class DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken);
    }
    private sealed class ObservedContent(Stream stream) : StreamContent(stream)
    {
        internal int Disposals { get; private set; }
        protected override void Dispose(bool disposing) { if (disposing) Disposals++; base.Dispose(disposing); }
    }
    private sealed class ObservedStream() : MemoryStream(new byte[] { 1, 2, 3 }, false)
    {
        internal int Disposals { get; private set; }
        protected override void Dispose(bool disposing) { if (disposing) Disposals++; base.Dispose(disposing); }
    }
}
