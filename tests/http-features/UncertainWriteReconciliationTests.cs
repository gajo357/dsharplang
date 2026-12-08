using System.Net;
using System.Net.Sockets;
using System.Text;
using DSharp.HttpHosts.Generic;
using DSharp.HttpHosts.Web;
using DSharp.Runtime.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

public sealed class UncertainWriteReconciliationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExplicitRetryReconcilesAWriteAfterCallerDeadline(bool web)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var replyHeld = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = 0;
        var effects = 0;
        string? storedId = null, storedValue = null;

        async Task Serve()
        {
            for (var i = 0; i < 3; i++)
            {
                using var connection = await listener.AcceptTcpClientAsync(timeout.Token);
                await using var stream = connection.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);
                var requestLine = await reader.ReadLineAsync(timeout.Token);
                if (requestLine != "POST /write HTTP/1.1") throw new IOException("Unexpected request line.");
                var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                while (true)
                {
                    var line = await reader.ReadLineAsync(timeout.Token) ?? throw new IOException("Missing header terminator.");
                    if (line.Length == 0) break;
                    var colon = line.IndexOf(':');
                    if (colon <= 0 || !headers.TryAdd(line[..colon], line[(colon + 1)..].Trim()))
                        throw new IOException("Invalid or duplicate header.");
                }
                var id = headers["X-Operation-Id"];
                var value = headers["X-Test-Value"];
                Interlocked.Increment(ref requests);
                string status;
                if (storedId is null)
                {
                    storedId = id; storedValue = value;
                    Interlocked.Increment(ref effects);
                    status = "201 Created";
                }
                else if (storedId == id && storedValue == value) status = "200 OK";
                else status = "409 Conflict";
                var response = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(response, timeout.Token);
                await stream.FlushAsync(timeout.Token);
            }
        }

        var server = Serve();
        HttpMessageHandler CreateHandler()
        {
            var inner = CookieDisabledHandler.Create();
            inner.UseProxy = false;
            return new HoldFirstReply(inner, replyHeld);
        }
        using IHost host = web ? WebProbeHost.Create(CreateHandler) : GenericProbeHost.Create(CreateHandler);
        try
        {
            await host.StartAsync(timeout.Token);
            var factory = host.Services.GetRequiredService<IHttpClientFactory>();
            async Task<HttpStatusCode> Send(string value, CancellationToken cancellationToken)
            {
                using var client = factory.CreateClient("probe");
                using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/write");
                request.Headers.Add("X-Operation-Id", "operation-1");
                request.Headers.Add("X-Test-Value", value);
                using var response = await client.SendAsync(request, cancellationToken);
                return response.StatusCode;
            }

            using var caller = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
            var first = Send("value-a", caller.Token);
            await replyHeld.Task.WaitAsync(timeout.Token);
            Assert.Equal(1, Volatile.Read(ref requests));
            Assert.Equal(1, Volatile.Read(ref effects));
            caller.CancelAfter(TimeSpan.FromMilliseconds(50));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
            Assert.True(caller.IsCancellationRequested);
            Assert.Equal(1, Volatile.Read(ref requests));
            Assert.Equal(HttpStatusCode.OK, await Send("value-a", timeout.Token));
            Assert.Equal(HttpStatusCode.Conflict, await Send("value-b", timeout.Token));
            await server.WaitAsync(timeout.Token);
            Assert.Equal(3, requests);
            Assert.Equal(1, effects);
            Assert.Equal("operation-1", storedId);
            Assert.Equal("value-a", storedValue);
        }
        finally
        {
            timeout.Cancel(); listener.Stop();
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try { await host.StopAsync(shutdown.Token); }
            finally { try { await server; } catch (OperationCanceledException) { } catch (SocketException) { } }
        }
    }

    // This controlled handler creates the uncertain caller observation after the
    // loopback server has responded. It is not the production cancellation path.
    private sealed class HoldFirstReply(HttpMessageHandler inner, TaskCompletionSource held) : DelegatingHandler(inner)
    {
        private int sends;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var first = Interlocked.Increment(ref sends) == 1;
            var response = await base.SendAsync(request, token);
            if (!first) return response;
            using (response)
            {
                held.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                throw new InvalidOperationException("The held response unexpectedly completed.");
            }
        }
    }
}
