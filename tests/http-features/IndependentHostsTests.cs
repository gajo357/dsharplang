using System.Collections.Concurrent;
using System.Net;
using System.Text;
using DSharp.HttpHosts.Generic;
using DSharp.HttpHosts.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Xunit;

public sealed class IndependentHostsTests
{
    [Fact]
    public async Task SeparateHostsRouteToOwnHandlersWithoutLoggingSyntheticSecrets()
    {
        var first = 0; var second = 0; var arrived = 0;
        var bothEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Enter(Action count)
        {
            count();
            if (Interlocked.Increment(ref arrived) == 2) bothEntered.TrySetResult();
        }
        var logs = new CaptureLogs();
        using IHost generic = GenericProbeHost.Create(() => new FakeHandler(() => Enter(() => Interlocked.Increment(ref first)), bothEntered.Task), logs);
        using IHost web = WebProbeHost.Create(() => new FakeHandler(() => Enter(() => Interlocked.Increment(ref second)), bothEntered.Task), logs);
        await generic.StartAsync(); await web.StartAsync();
        try
        {
            using var a = generic.Services.GetRequiredService<IHttpClientFactory>().CreateClient("probe");
            using var b = web.Services.GetRequiredService<IHttpClientFactory>().CreateClient("probe");
            async Task<HttpResponseMessage> Send(HttpClient client)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "https://invalid.example/path?token=query-secret");
                request.Headers.Add("X-Fake", "header-secret");
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "credential-secret");
                request.Content = new StringContent("body-secret", Encoding.UTF8);
                return await client.SendAsync(request);
            }
            var responses = await Task.WhenAll(Send(a), Send(b));
            using var ra = responses[0]; using var rb = responses[1];
            Assert.Equal(HttpStatusCode.Accepted, ra.StatusCode); Assert.Equal(HttpStatusCode.Accepted, rb.StatusCode);
            Assert.Equal(1, first); Assert.Equal(1, second);
            var text = string.Join('\n', logs.Lines);
            Assert.Contains("Now listening", text);
            Assert.DoesNotContain("credential-secret", text); Assert.DoesNotContain("query-secret", text); Assert.DoesNotContain("header-secret", text); Assert.DoesNotContain("body-secret", text);
        }
        finally { await web.StopAsync(); await generic.StopAsync(); }
    }
    private sealed class FakeHandler(Action called, Task bothEntered) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Contains("query-secret", request.RequestUri!.Query);
            Assert.Equal("header-secret", Assert.Single(request.Headers.GetValues("X-Fake")));
            Assert.Equal("credential-secret", request.Headers.Authorization?.Parameter);
            Assert.Equal("body-secret", await request.Content!.ReadAsStringAsync(cancellationToken));
            called();
            await bothEntered.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.Accepted);
        }
    }
    private sealed class CaptureLogs : ILoggerProvider, ILogger
    {
        internal ConcurrentQueue<string> Lines { get; } = new();
        public ILogger CreateLogger(string categoryName) => this;
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Lines.Enqueue(formatter(state, exception));
            if (exception is not null) Lines.Enqueue(exception.ToString());
            if (state is IEnumerable<KeyValuePair<string, object?>> fields)
                foreach (var field in fields) Lines.Enqueue($"{field.Key}={field.Value}");
        }
    }
}
