using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests;

public sealed class CheckedSubscriptionSelectionTests
{
    private static readonly JsonScalarRecordSchema Schema = new([new("amount", JsonRecordFieldKind.Integer)]);
    private static readonly ConfigurationRegistration Settings =
        new(Schema, [new("test", null)], [], defaults: """{"amount":0}"""u8.ToArray());
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(15);

    [Fact]
    public async Task SelectsEachExplicitSubscriptionWithItsOwnResultType()
    {
        var host = new CheckedApplicationHost<IProvider>();
        var provider = new Provider();
        var predicateCalls = 0;
        var first = Route<int>("First", provider, "first.a", "first.b") with
        {
            Specializations = [Candidate("Positive", message => { predicateCalls++; return message.Amount > 0; })]
        };
        var other = Route<string>("Other", provider, "other");
        var direct = Route<int>("Direct", provider) with
        {
            Specializations = [Candidate("DirectCandidate", _ => throw new InvalidOperationException())]
        };
        var signal = new CheckedHostDeclaration<IProvider, Signal, int>("Signal", "Provider", provider, false,
            UnexpectedActor, static (_, _) => throw new InvalidOperationException())
        {
            DefaultActorType = typeof(Fallback),
            Subscriptions = [new("signal", "Signal", typeof(Signal))],
            SubscriptionInput = TargetedJsonContract<Signal>.Unit("signal")
        };

        Assert.Equal(CheckedSelectionStatus.Unavailable, host.SelectSubscriptions(new Notice(1)).Status);
        Assert.Null(await Start(host, provider, [first, other, direct, signal]));
        Assert.Equal(0, predicateCalls);

        var result = host.SelectSubscriptions(new Notice(1));
        Assert.Equal(CheckedSelectionStatus.Selected, result.Status);
        Assert.Null(result.FailedSubscriptionId);
        var byId = result.Selections.ToDictionary(item => item.Subscription.Declaration.Id);
        Assert.Equal(3, byId.Count);
        foreach (var id in new[] { "first.a", "first.b" })
        {
            var match = byId[id];
            Assert.Equal("notice", match.Subscription.ContractId);
            Assert.True(match.Subscription.Contract.Matches(first.SubscriptionInput!.Metadata.Bytes));
            Assert.Equal(new(CheckedSelectionStatus.Selected, "First", "Positive", typeof(Specialized),
                typeof(Notice), typeof(int)), match.Route);
        }
        Assert.Equal(new(CheckedSelectionStatus.Selected, "Other", "Other", typeof(Fallback),
            typeof(Notice), typeof(string)), byId["other"].Route);
        Assert.Equal(2, predicateCalls);

        var unit = Assert.Single(host.SelectSubscriptions(new Signal()).Selections);
        Assert.Equal("signal", unit.Subscription.Declaration.Id);
        var noMatch = host.SelectSubscriptions<object>(new Notice(1));
        Assert.Equal(CheckedSelectionStatus.Selected, noMatch.Status);
        Assert.Empty(noMatch.Selections);
        Assert.Equal(2, predicateCalls);
        await host.StopAsync();
        Assert.Equal(CheckedSelectionStatus.Unavailable, host.SelectSubscriptions(new Notice(1)).Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RefusesWithoutReturningAnyOtherSelection(bool throws)
    {
        var host = new CheckedApplicationHost<IProvider>();
        var provider = new Provider();
        var good = Route<int>("Good", provider, "good");
        var bad = Route<int>("Bad", provider, "bad") with
        {
            Specializations = throws ? [Candidate("Throws", _ => throw new InvalidOperationException())] : [],
            DefaultActorType = throws ? typeof(Fallback) : null
        };
        Assert.Null(await Start(host, provider, [good, bad]));

        var refused = host.SelectSubscriptions(new Notice(0));
        Assert.Equal(throws ? CheckedSelectionStatus.PredicateFault : CheckedSelectionStatus.Unavailable, refused.Status);
        Assert.Equal("bad", refused.FailedSubscriptionId);
        Assert.Empty(refused.Selections);
        await host.StopAsync();
    }

    [Fact]
    public async Task ShutdownDrainsSelectionBeforeReleasingTheProvider()
    {
        var host = new CheckedApplicationHost<IProvider>();
        var provider = new Provider();
        var evaluating = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var finish = new ManualResetEventSlim();
        var route = Route<int>("Target", provider, "target") with
        {
            Specializations = [Candidate("Positive", _ =>
            {
                evaluating.SetResult();
                return finish.Wait(Deadline) ? true : throw new TimeoutException();
            })]
        };
        var released = false;
        Assert.Null(await Start(host, provider, [route], () => { released = true; return ValueTask.CompletedTask; }));

        var selection = Task.Run(() => host.SelectSubscriptions(new Notice(1)));
        try
        {
            await evaluating.Task.WaitAsync(Deadline);
            var stopping = host.StopAsync();
            Assert.False(stopping.IsCompleted);
            Assert.False(released);
            Assert.Equal(CheckedSelectionStatus.Unavailable, host.SelectSubscriptions(new Notice(1)).Status);
            finish.Set();
            Assert.Equal(CheckedSelectionStatus.Selected, (await selection.WaitAsync(Deadline)).Status);
            await stopping.WaitAsync(Deadline);
            Assert.True(released);
        }
        finally
        {
            finish.Set();
            await selection.WaitAsync(Deadline);
            await host.StopAsync().WaitAsync(Deadline);
        }
    }

    private static CheckedHostDeclaration<IProvider, Notice, TResult> Route<TResult>(string target, Provider provider,
        params string[] subscriptions) => new(target, "Provider", provider, false,
            UnexpectedActor, static (_, _) => throw new InvalidOperationException())
        {
            DefaultActorType = typeof(Fallback),
            Subscriptions = subscriptions.Select(id => new CheckedHostSubscription(id, target, typeof(Notice))).ToArray(),
            SubscriptionInput = TargetedJsonContract<Notice>.InputRecord("notice", Schema,
                _ => throw new InvalidOperationException(), _ => throw new InvalidOperationException())
        };

    private static CheckedHostSpecialization Candidate(string actor, Func<Notice, bool> predicate) =>
        new(actor, typeof(Specialized), []) { CanHandle = predicate };

    private static Task<HostStartupFailure?> Start(CheckedApplicationHost<IProvider> host, Provider provider,
        CheckedHostRegistration<IProvider>[] routes, Func<ValueTask>? release = null) =>
        host.StartRoutesAsync(provider, _ => routes, Settings, "test", [],
            (value, _, _) => ValueTask.FromResult(new OpenedHostProvider<IProvider>(
                value, release ?? (static () => ValueTask.CompletedTask))));

    private static object UnexpectedActor(IProvider provider, object? dispatcher) => throw new InvalidOperationException();

    private interface IProvider;
    private sealed class Provider : IProvider;
    private sealed class Fallback;
    private sealed class Specialized;
    private sealed record Notice(int Amount);
    private readonly record struct Signal;
}
