using System.Net;
using DSharp.HttpHosts.Generic;
using DSharp.HttpHosts.Web;
using DSharp.Runtime.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

public sealed class FactoryStatusRetryBoundaryTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task FailureUsesOneSendUntilCallerStartsAnotherOperation(bool web, bool transportFault)
    {
        var calls = 0;
        var requests = new List<HttpRequestMessage>();
        var responses = new List<HttpResponseMessage>();
        Task<HttpResponseMessage> Reply(HttpRequestMessage request)
        {
            requests.Add(request);
            var number = Interlocked.Increment(ref calls);
            if (number == 1 && transportFault) throw new HttpRequestException("controlled transport failure");
            var response = new HttpResponseMessage(number == 1 ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK);
            responses.Add(response);
            return Task.FromResult(response);
        }

        using IHost host = web
            ? WebProbeHost.Create(() => new DelegateHandler((request, _) => Reply(request)))
            : GenericProbeHost.Create(() => new DelegateHandler((request, _) => Reply(request)));
        await host.StartAsync();
        try
        {
            var factory = new RecordingFactory(host.Services.GetRequiredService<IHttpClientFactory>());
            var attempt = new FactoryStatusAttempt(factory, new[] { "probe" }, "probe");
            var uri = new Uri("https://invalid.example/status");

            if (transportFault)
                await Assert.ThrowsAsync<HttpRequestException>(() => attempt.GetStatusAsync(uri, CancellationToken.None));
            else
                Assert.Equal(503, await attempt.GetStatusAsync(uri, CancellationToken.None));

            Assert.Equal(1, calls);
            Assert.Single(factory.Clients);
            Assert.Single(requests);
            Assert.Throws<ObjectDisposedException>(() => factory.Clients[0].CancelPendingRequests());
            Assert.Throws<ObjectDisposedException>(() => requests[0].Content = null);
            if (!transportFault)
                Assert.Throws<ObjectDisposedException>(() => Assert.Single(responses).Content = null);

            Assert.Equal(200, await attempt.GetStatusAsync(uri, CancellationToken.None));
            Assert.Equal(2, calls);
            Assert.Equal(new[] { "probe", "probe" }, factory.Names);
            Assert.Equal(2, factory.Clients.Count);
            Assert.Equal(2, requests.Count);
            Assert.NotSame(requests[0], requests[1]);
            Assert.All(factory.Clients, client => Assert.Throws<ObjectDisposedException>(() => client.CancelPendingRequests()));
            Assert.All(requests, request => Assert.Throws<ObjectDisposedException>(() => request.Content = null));
            Assert.All(responses, response => Assert.Throws<ObjectDisposedException>(() => response.Content = null));
        }
        finally
        {
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await host.StopAsync(shutdown.Token);
        }
    }

    private sealed class RecordingFactory(IHttpClientFactory inner) : IHttpClientFactory
    {
        internal List<string> Names { get; } = [];
        internal List<HttpClient> Clients { get; } = [];
        public HttpClient CreateClient(string name)
        {
            Names.Add(name);
            var client = inner.CreateClient(name);
            Clients.Add(client);
            return client;
        }
    }

    private sealed class DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken);
    }
}
