using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests;

public sealed class MultipleTargetedExecutionLifetimeTests
{
    [Fact]
    public async Task OnlyTheBoundStoreRunsWorkAndShutdownWaitsForTheActiveRoute()
    {
        var unit = TargetedJsonContract<Unit>.Unit("unit");
        var read = new TargetedIntakeRoute<Unit, int>("Read", "read", "reader", unit, TargetedJsonContract<int>.Scalar("integer"));
        var describe = new TargetedIntakeRoute<Unit, string>("Describe", "describe", "description", unit,
            TargetedJsonContract<string>.Scalar("text"));
        var store = new Intake();
        var dispatcher = new CheckedTargetedDispatcher("app", store,
            [new CheckedTargetedRoute<Unit, int>(read), new CheckedTargetedRoute<Unit, string>(describe)]);
        var provider = new Provider();
        var settings = new ConfigurationRegistration(new([]), [new("default", null)], [], defaults: "{}"u8.ToArray());
        var host = new CheckedApplicationHost<IProvider>();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var timeout = TimeSpan.FromSeconds(15);
        var disposals = 0;

        Assert.Equal("unavailable", await host.TryRunTargetedAsync(store, _ => throw new InvalidOperationException(), "unavailable"));
        Assert.Null(await host.StartRoutesAsync(provider, _ =>
        [
            new CheckedHostDeclaration<IProvider, Unit, int>(read.LocalKey, "Reader", provider, false,
                (resource, _) => resource, (_, _) => Task.FromResult(7)),
            new CheckedHostDeclaration<IProvider, Unit, string>(describe.LocalKey, "Reader", provider, false,
                (resource, _) => resource, async (_, _) =>
                {
                    entered.SetResult();
                    await finish.Task.WaitAsync(timeout);
                    return "done";
                })
        ], settings, "default", [], (resource, _, _) =>
            ValueTask.FromResult(new OpenedHostProvider<IProvider>(resource, () =>
            {
                disposals++;
                return ValueTask.CompletedTask;
            })), dispatcher: dispatcher));
        Assert.Equal("unavailable", await host.TryRunTargetedAsync(new Intake(), _ => throw new InvalidOperationException(), "unavailable"));

        var execution = host.TryRunTargetedAsync(store, async routes =>
        {
            Assert.Equal(new[] { "describe", "read" }, routes.Keys.Order().ToArray());
            return await routes["describe"].Implementations["description"]("{}"u8.ToArray(), CancellationToken.None);
        }, unavailable: null);
        await entered.Task.WaitAsync(timeout);
        var stop = host.StopAsync();
        try
        {
            Assert.False(stop.IsCompleted);
            Assert.Equal(0, disposals);
            Assert.Equal("unavailable", await host.TryRunTargetedAsync(store, _ => throw new InvalidOperationException(), "unavailable"));
        }
        finally { finish.TrySetResult(); }

        var outcome = Assert.IsType<AttemptObservation<TargetedCompletion>>(await execution.WaitAsync(timeout));
        Assert.True(outcome.HasResult);
        Assert.Equal("\"done\""u8.ToArray(), outcome.Result.Payload);
        Assert.False((await stop.WaitAsync(timeout)).CleanupFailed);
        Assert.Equal(1, disposals);
    }

    private readonly record struct Unit;
    private interface IProvider;
    private sealed class Provider : IProvider;

    private sealed class Intake : ITargetedIntakeStore
    {
        public TimeSpan RetentionHorizon => TimeSpan.FromDays(1);
        public void ValidateReady(string applicationId) { }
        public Guid Accept(TargetedRequest request, Func<string?> selectImplementation, TargetedParentFence? parent) =>
            throw new InvalidOperationException("No submission is expected.");
    }
}
