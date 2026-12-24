using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests;

public sealed class HostStopTests
{
    [Fact]
    public async Task StopsDuringOpen()
    {
        var host = new CheckedApplicationHost<IReader, int, int>();
        var schema = new JsonScalarRecordSchema([new("number", JsonRecordFieldKind.Integer)]);
        var settings = new ConfigurationRegistration(schema, [new("test", null)], [], defaults: "{\"number\":42}"u8.ToArray());
        var provider = new object();
        var opened = Barrier();
        var allowOpenReturn = Barrier();
        var cancelled = Barrier();
        var releasing = Barrier();
        var allowRelease = Barrier();
        var activations = 0;
        var releases = 0;
        var deadline = TimeSpan.FromSeconds(10);

        var starting = host.StartAsync(provider, supplied => new("Worker", "Reader", supplied, false,
            (reader, _) => { Interlocked.Increment(ref activations); return reader; },
            (actor, message) => Task.FromResult(((IReader)actor).Read() + message)),
            settings, "test", [], async (_, snapshot, token) =>
            {
                var acquisition = new OpenedHostProvider<IReader>(new Reader(Assert.IsType<int>(snapshot.ValueAt(0))), async () =>
                {
                    Interlocked.Increment(ref releases);
                    releasing.SetResult();
                    await allowRelease.Task;
                });
                using var registration = token.Register(() => cancelled.TrySetResult());
                opened.SetResult();
                await allowOpenReturn.Task;
                return acquisition;
            });

        await opened.Task.WaitAsync(deadline);
        var stopping = host.StopAsync();
        await cancelled.Task.WaitAsync(deadline);
        Assert.Same(stopping, host.StopAsync());
        Assert.False(stopping.IsCompleted);
        Assert.False(starting.IsCompleted);
        Assert.Equal(0, releases);
        Assert.False(host.IsReady);
        Assert.Null(await host.TryRunAsync("Worker", 0));

        allowOpenReturn.SetResult();
        await releasing.Task.WaitAsync(deadline);
        Assert.False(stopping.IsCompleted);
        Assert.False(starting.IsCompleted);
        Assert.Equal(1, releases);
        allowRelease.SetResult();

        Assert.Equal(new HostStartupFailure(HostStartupFailureKind.Cancelled), await starting.WaitAsync(deadline));
        Assert.Equal(new HostShutdownResult(false, false), await stopping.WaitAsync(deadline));
        Assert.Equal(1, releases);
        Assert.Equal(0, activations);
        Assert.Null(await host.TryRunAsync("Worker", 0));
    }

    private static TaskCompletionSource Barrier() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private interface IReader { int Read(); }

    private sealed class Reader(int number) : IReader
    {
        public int Read() => number;
    }
}
