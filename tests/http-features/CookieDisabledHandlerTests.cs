using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.Http.Headers;
using System.Text;
using DSharp.HttpHosts.Generic;
using DSharp.HttpHosts.Web;
using DSharp.Runtime.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

public sealed class CookieDisabledHandlerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FactoryClientsDoNotShareAutomaticCookiesOrRequestHeaders(bool web)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var endpoint = (IPEndPoint)listener.LocalEndpoint;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var requests = new ConcurrentDictionary<string, WireRequest>();
        var overlap = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var arrivals = 0; var handlerCount = 0;
        var server = Serve();
        using IHost host = web ? WebProbeHost.Create(CreateHandler) : GenericProbeHost.Create(CreateHandler);
        SocketsHttpHandler CreateHandler()
        {
            Interlocked.Increment(ref handlerCount);
            var handler = CookieDisabledHandler.Create();
            handler.UseProxy = false; // Test traffic is confined to this loopback server.
            return handler;
        }
        async Task Serve()
        {
            var connections = new List<Task>();
            for (var i = 0; i < 4; i++)
            {
                var connection = await listener.AcceptTcpClientAsync(timeout.Token);
                connections.Add(ServeConnection(connection));
            }
            await Task.WhenAll(connections);
        }
        async Task ServeConnection(TcpClient connection)
        {
            using (connection)
            {
                await using var stream = connection.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);
                var start = await reader.ReadLineAsync(timeout.Token) ?? throw new IOException("Missing request line.");
                var parts = start.Split(' ');
                if (parts.Length != 3 || parts[0] != "GET") throw new IOException("Unexpected request line.");
                var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                while (true)
                {
                    var line = await reader.ReadLineAsync(timeout.Token) ?? throw new IOException("Missing header terminator.");
                    if (line.Length == 0) break;
                    var colon = line.IndexOf(':');
                    if (colon <= 0 || !headers.TryAdd(line[..colon], line[(colon + 1)..].Trim())) throw new IOException("Invalid or duplicate header.");
                }
                if (!requests.TryAdd(parts[1], new WireRequest(headers.GetValueOrDefault("Cookie"), headers.GetValueOrDefault("Authorization"), headers.GetValueOrDefault("X-Context"))))
                    throw new IOException("Duplicate path.");
                if (parts[1] != "/seed")
                {
                    if (Interlocked.Increment(ref arrivals) == 3) overlap.TrySetResult();
                    await overlap.Task.WaitAsync(timeout.Token);
                }
                var bytes = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 0\r\nSet-Cookie: shared=must-not-leak; Path=/\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(bytes, timeout.Token);
                await stream.FlushAsync(timeout.Token);
            }
        }
        async Task Send(IHttpClientFactory factory, string path, string? value)
        {
            using var client = factory.CreateClient("probe");
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"http://127.0.0.1:{endpoint.Port}{path}"));
            if (value is not null)
            {
                request.Headers.TryAddWithoutValidation("Cookie", $"tenant={value}");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", value);
                request.Headers.Add("X-Context", value);
            }
            using var response = await client.SendAsync(request, timeout.Token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        try
        {
            await host.StartAsync(timeout.Token);
            var factory = host.Services.GetRequiredService<IHttpClientFactory>();
            await Send(factory, "/seed", null);
            await Task.WhenAll(Send(factory, "/a", "a"), Send(factory, "/b", "b"), Send(factory, "/none", null));
            await server.WaitAsync(timeout.Token);
            Assert.Equal(1, handlerCount); // Every wrapper used one pooled handler.
            Assert.Equal(4, requests.Count);
            Assert.Equal(new WireRequest(null, null, null), requests["/seed"]);
            Assert.Equal(new WireRequest("tenant=a", "Bearer a", "a"), requests["/a"]);
            Assert.Equal(new WireRequest("tenant=b", "Bearer b", "b"), requests["/b"]);
            Assert.Equal(new WireRequest(null, null, null), requests["/none"]);
        }
        finally
        {
            timeout.Cancel(); listener.Stop();
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try { await host.StopAsync(shutdown.Token); }
            finally { try { await server; } catch (OperationCanceledException) { } catch (SocketException) { } }
        }
    }
    private sealed record WireRequest(string? Cookie, string? Authorization, string? Context);
}
