using System.Net;
using DSharp.HttpHosts.Generic;
using DSharp.HttpHosts.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace DSharp.Runtime.Http.Tests;

public sealed class HttpSetupTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BothHostsStartResolveAndDispose(bool web)
    {
        var calls = 0;
        using IHost host = web ? WebProbeHost.Create(() => new FakeHandler(() => Interlocked.Increment(ref calls)))
                               : GenericProbeHost.Create(() => new FakeHandler(() => Interlocked.Increment(ref calls)));
        await host.StartAsync();
        try
        {
            var factory = host.Services.GetRequiredService<IHttpClientFactory>();
            using var client = factory.CreateClient("probe");
            using var response = await client.GetAsync("https://invalid.example/path?token=fake-secret");
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            Assert.Equal(1, calls);
        }
        finally { await host.StopAsync(); }
    }

    private sealed class FakeHandler(Action called) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            called();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Accepted));
        }
    }
}
