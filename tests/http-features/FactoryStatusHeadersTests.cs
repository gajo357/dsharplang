using System.Collections.Concurrent;
using System.Net;
using DSharp.HttpHosts.Generic;
using DSharp.HttpHosts.Web;
using DSharp.Runtime.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

public sealed class FactoryStatusHeadersTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FactoryAttemptsIsolateHeadersAndDisposeOwnedObjects(bool web)
    {
        var observed = new ConcurrentDictionary<string, (string?, string?, string?)>();
        var requests = new ConcurrentBag<HttpRequestMessage>();
        var responses = new ConcurrentBag<HttpResponseMessage>();
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var count = 0;
        HttpMessageHandler Handler() => new DelegateHandler(async (request, token) =>
        {
            requests.Add(request);
            string? Header(string name) => request.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : null;
            Assert.True(observed.TryAdd(request.RequestUri!.AbsolutePath, (Header("Cookie"), Header("Authorization"), Header("X-Context"))));
            if (Interlocked.Increment(ref count) == 3) arrived.TrySetResult();
            await arrived.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            var response = new HttpResponseMessage(HttpStatusCode.BadRequest);
            responses.Add(response);
            return response;
        });
        using IHost host = web ? WebProbeHost.Create(Handler) : GenericProbeHost.Create(Handler);
        await host.StartAsync();
        try
        {
            var factory = new RecordingFactory(host.Services.GetRequiredService<IHttpClientFactory>());
            var attempt = new FactoryStatusAttempt(factory, new[] { "probe" }, "probe");
            static KeyValuePair<string, string>[] Headers(string tenant) =>
                [new("Cookie", $"tenant={tenant}"), new("Authorization", $"Bearer token-{tenant}"), new("X-Context", $"context-{tenant}")];
            var results = await Task.WhenAll(
                attempt.GetStatusAsync(new Uri("https://invalid.example/a"), Headers("a"), CancellationToken.None),
                attempt.GetStatusAsync(new Uri("https://invalid.example/b"), Headers("b"), CancellationToken.None),
                attempt.GetStatusAsync(new Uri("https://invalid.example/none"), Array.Empty<KeyValuePair<string, string>>(), CancellationToken.None));
            Assert.All(results, status => Assert.Equal(400, status));
            Assert.Equal(("tenant=a", "Bearer token-a", "context-a"), observed["/a"]);
            Assert.Equal(("tenant=b", "Bearer token-b", "context-b"), observed["/b"]);
            Assert.Equal((null, null, null), observed["/none"]);
            Assert.Equal(3, factory.Clients.Count);
            Assert.All(factory.Names, name => Assert.Equal("probe", name));
            Assert.All(factory.Clients, client => Assert.Throws<ObjectDisposedException>(() => client.CancelPendingRequests()));
            Assert.Equal(3, requests.Count); Assert.Equal(3, responses.Count);
            Assert.All(requests, request => Assert.Throws<ObjectDisposedException>(() => request.Content = null));
            Assert.All(responses, response => Assert.Throws<ObjectDisposedException>(() => response.Content = null));
        }
        finally
        {
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await host.StopAsync(shutdown.Token);
        }
    }

    [Fact]
    public async Task InvalidHeaderIsRejectedBeforeFactoryAcquisition()
    {
        var factory = new RecordingFactory(new DelegateFactory(() => throw new InvalidOperationException("must not acquire")));
        var attempt = new FactoryStatusAttempt(factory, new[] { "probe" }, "probe");
        var error = await Assert.ThrowsAsync<ArgumentException>(() => attempt.GetStatusAsync(
            new Uri("https://invalid.example"), [new("Bad Header", "synthetic-secret")], CancellationToken.None));
        Assert.DoesNotContain("synthetic-secret", error.ToString());
        Assert.Empty(factory.Names);
    }

    [Fact]
    public async Task HeaderAttemptFaultDisposesClientAndRequest()
    {
        HttpRequestMessage? captured = null;
        using var handler = new DelegateHandler((request, _) => { captured = request; throw new IOException("controlled"); });
        var factory = new RecordingFactory(new DelegateFactory(() => new HttpClient(handler, false)));
        var attempt = new FactoryStatusAttempt(factory, new[] { "probe" }, "probe");
        await Assert.ThrowsAsync<IOException>(() => attempt.GetStatusAsync(new Uri("https://invalid.example"), [new("X-Context", "value")], CancellationToken.None));
        Assert.Single(factory.Clients);
        Assert.Throws<ObjectDisposedException>(() => factory.Clients.Single().CancelPendingRequests());
        Assert.NotNull(captured);
        Assert.Throws<ObjectDisposedException>(() => captured!.Content = null);
    }

    [Fact]
    public async Task HeaderAttemptWaitsForCancelledSendToTerminateBeforeCleanup()
    {
        HttpRequestMessage? captured = null;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var terminated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var handler = new DelegateHandler(async (request, token) =>
        {
            captured = request;
            using var registration = token.Register(() => cancelled.TrySetResult());
            entered.TrySetResult();
            try { await release.Task; token.ThrowIfCancellationRequested(); throw new InvalidOperationException(); }
            finally { terminated.TrySetResult(); }
        });
        var factory = new RecordingFactory(new DelegateFactory(() => new HttpClient(handler, false)));
        var attempt = new FactoryStatusAttempt(factory, new[] { "probe" }, "probe");
        using var cancellation = new CancellationTokenSource();
        var operation = attempt.GetStatusAsync(new Uri("https://invalid.example"), [new("X-Context", "value")], cancellation.Token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10)); cancellation.Cancel();
            await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(operation.IsCompleted); Assert.False(terminated.Task.IsCompleted);
        }
        finally { release.TrySetResult(); }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.True(terminated.Task.IsCompletedSuccessfully);
        Assert.Single(factory.Clients);
        Assert.Throws<ObjectDisposedException>(() => factory.Clients.Single().CancelPendingRequests());
        Assert.NotNull(captured);
        Assert.Throws<ObjectDisposedException>(() => captured!.Content = null);
    }

    private sealed class RecordingFactory(IHttpClientFactory inner) : IHttpClientFactory
    {
        internal ConcurrentBag<string> Names { get; } = [];
        internal ConcurrentBag<HttpClient> Clients { get; } = [];
        public HttpClient CreateClient(string name)
        {
            Names.Add(name);
            var client = inner.CreateClient(name);
            Assert.False(client.DefaultRequestHeaders.Contains("Cookie"));
            Assert.False(client.DefaultRequestHeaders.Contains("Authorization"));
            Assert.False(client.DefaultRequestHeaders.Contains("X-Context"));
            Clients.Add(client);
            return client;
        }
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
