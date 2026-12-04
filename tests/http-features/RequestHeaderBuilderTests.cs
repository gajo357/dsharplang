using System.Collections.Concurrent;
using System.Net;
using DSharp.HttpHosts.Generic;
using DSharp.HttpHosts.Web;
using DSharp.Runtime.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

public sealed class RequestHeaderBuilderTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FactoryRequestsKeepCopiedHeadersSeparateAcrossOverlappingSends(bool web)
    {
        var observed = new ConcurrentDictionary<string, HeaderValues>();
        var allEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var arrivals = 0;
        using IHost host = web ? WebProbeHost.Create(CreateHandler) : GenericProbeHost.Create(CreateHandler);
        HttpMessageHandler CreateHandler() => new DelegateHandler(async (request, cancellationToken) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            string? Get(string name) => request.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : null;
            if (!observed.TryAdd(path, new HeaderValues(Get("Cookie"), Get("Authorization"), Get("X-Context"))))
                throw new InvalidOperationException("Duplicate controlled request.");
            if (Interlocked.Increment(ref arrivals) == 3) allEntered.TrySetResult();
            await allEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.Accepted);
        });
        await host.StartAsync();
        try
        {
            var factory = host.Services.GetRequiredService<IHttpClientFactory>();
            var firstInput = new List<KeyValuePair<string, string>>
            {
                new("Cookie", "tenant=a"), new("Authorization", "Bearer token-a"), new("X-Context", "context-a")
            };
            var secondInput = new List<KeyValuePair<string, string>>
            {
                new("Cookie", "tenant=b"), new("Authorization", "Bearer token-b"), new("X-Context", "context-b")
            };
            using var first = RequestHeaderBuilder.Create(HttpMethod.Get, new Uri("https://invalid.example/a"), firstInput);
            using var second = RequestHeaderBuilder.Create(HttpMethod.Get, new Uri("https://invalid.example/b"), secondInput);
            using var empty = RequestHeaderBuilder.Create(HttpMethod.Get, new Uri("https://invalid.example/none"), Array.Empty<KeyValuePair<string, string>>());
            firstInput.Clear(); firstInput.Add(new("X-Context", "mutated")); secondInput.Clear();
            using var clientA = factory.CreateClient("probe");
            using var clientB = factory.CreateClient("probe");
            using var clientC = factory.CreateClient("probe");
            foreach (var client in new[] { clientA, clientB, clientC })
            {
                Assert.False(client.DefaultRequestHeaders.Contains("Authorization"));
                Assert.False(client.DefaultRequestHeaders.Contains("Cookie"));
                Assert.False(client.DefaultRequestHeaders.Contains("X-Context"));
            }
            async Task<HttpStatusCode> Send(HttpClient client, HttpRequestMessage request)
            {
                using var response = await client.SendAsync(request);
                return response.StatusCode;
            }
            var statuses = await Task.WhenAll(Send(clientA, first), Send(clientB, second), Send(clientC, empty));
            Assert.All(statuses, status => Assert.Equal(HttpStatusCode.Accepted, status));
            Assert.Equal(3, observed.Count);
            Assert.Equal(new HeaderValues("tenant=a", "Bearer token-a", "context-a"), observed["/a"]);
            Assert.Equal(new HeaderValues("tenant=b", "Bearer token-b", "context-b"), observed["/b"]);
            Assert.Equal(new HeaderValues(null, null, null), observed["/none"]);
        }
        finally
        {
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await host.StopAsync(shutdown.Token);
        }
    }

    [Fact]
    public void InvalidHeadersAreRejectedWithoutSensitiveDetails()
    {
        const string secret = "synthetic-secret-value";
        var invalid = new[]
        {
            new KeyValuePair<string, string>($"{secret} bad", "safe"),
            new KeyValuePair<string, string>("Bad Header", secret),
            new KeyValuePair<string, string>("Authorization", $"Bearer {secret}\r\nInjected: value"),
            new KeyValuePair<string, string>("Content-Type", secret),
            new KeyValuePair<string, string>(null!, secret),
            new KeyValuePair<string, string>("X-Context", null!)
        };
        foreach (var item in invalid)
        {
            var error = Assert.Throws<ArgumentException>(() => RequestHeaderBuilder.Create(HttpMethod.Get, new Uri("https://invalid.example"), new[] { item }));
            Assert.Null(error.InnerException);
            Assert.DoesNotContain(secret, error.ToString());
            Assert.Equal("Invalid HTTP request headers.", error.Message);
        }
    }

    [Fact]
    public void InvalidArgumentsAreRejectedBeforeHeaderConstruction()
    {
        var headers = Array.Empty<KeyValuePair<string, string>>();
        Assert.Throws<ArgumentNullException>(() => RequestHeaderBuilder.Create(null!, new Uri("https://invalid.example"), headers));
        Assert.Throws<ArgumentNullException>(() => RequestHeaderBuilder.Create(HttpMethod.Get, null!, headers));
        Assert.Throws<ArgumentNullException>(() => RequestHeaderBuilder.Create(HttpMethod.Get, new Uri("https://invalid.example"), null!));
        var error = Assert.Throws<ArgumentException>(() => RequestHeaderBuilder.Create(HttpMethod.Get, new Uri("relative?token=synthetic-secret", UriKind.Relative), headers));
        Assert.DoesNotContain("synthetic-secret", error.ToString());
    }

    private sealed class DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken);
    }
    private sealed record HeaderValues(string? Cookie, string? Authorization, string? Context);
}
