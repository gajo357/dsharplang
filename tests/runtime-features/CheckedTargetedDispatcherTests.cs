using System.Text;
using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests;

public sealed class CheckedTargetedDispatcherTests
{
    private const string Target = "Demo.Worker";
    private static readonly ActorRoute<Message, Unit> Route = new(Target);
    private static readonly JsonScalarRecordSchema MessageSchema = new([
        new("count", JsonRecordFieldKind.Int64), new("label", JsonRecordFieldKind.String),
        new("optional", JsonRecordFieldKind.NullableInteger)
    ]);

    [Fact]
    public async Task UsesOnlyTheBoundReadyHostAndCanonicalCheckedData()
    {
        var store = new Intake();
        var registration = Registration();
        var dispatcher = new CheckedTargetedDispatcher<Message, Unit>("app", registration, store);
        var host = new CheckedApplicationHost<IProvider, Message, Unit>();
        var openEntered = Barrier();
        var allowOpen = Barrier();
        var provider = new Provider();
        var releaseCount = 0;
        var activations = 0;
        var start = host.StartAsync(provider, supply => new(Target, "Provider", supply, false,
            (instance, _) => { Interlocked.Increment(ref activations); return instance; }, (_, _) => Task.FromResult(new Unit())),
            Settings(), "default", [], async (supply, _, _) =>
            {
                openEntered.SetResult();
                await allowOpen.Task;
                return new OpenedHostProvider<IProvider>(supply, () =>
                {
                    Interlocked.Increment(ref releaseCount);
                    return ValueTask.CompletedTask;
                });
            }, dispatcher: dispatcher);
        await openEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var scoped = dispatcher.ForSubmission("operation-1", registration);
        var message = new Message(9_007_199_254_740_993, "safe", null);
        await Fails(TargetedIntakeProblem.HostUnavailable, scoped.Dispatch(Route, message));
        Assert.Empty(store.Requests);
        allowOpen.SetResult();
        Assert.Null(await start.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.True(host.IsReady);
        Assert.Equal(TimeSpan.FromHours(1), dispatcher.RetentionHorizon);

        await Fails(TargetedIntakeProblem.UnknownTarget, scoped.Dispatch(new ActorRoute<Message, Unit>("Demo.Other"), message));
        await Fails(TargetedIntakeProblem.MissingContext, dispatcher.Dispatch(Route, message));
        await Fails(TargetedIntakeProblem.UnsupportedOperation, scoped.Invoke(Route, message));
        await Fails(TargetedIntakeProblem.UnsupportedOperation, scoped.Publish(new MessageContract<Message>("message"), message));
        await Fails(TargetedIntakeProblem.InvalidPayload, scoped.Dispatch(Route, new Message(1, "\uD800", 3)));
        Assert.Empty(store.Requests);

        var receipt = await scoped.Dispatch(Route, message);
        Assert.Equal(store.Invocation, receipt.InvocationId);
        Assert.Equal(0, activations);
        var accepted = Assert.Single(store.Requests);
        Assert.Equal("operation-1", accepted.SubmissionId);
        Assert.Equal("stable-target", accepted.RequestedTarget);
        Assert.Equal("stable-default", store.Selected);
        Assert.Equal("{\"count\":9007199254740993,\"label\":\"safe\",\"optional\":null}", Encoding.UTF8.GetString(accepted.Payload));
        Assert.Null(accepted.ParentInvocationId);
        Assert.Null(accepted.ParentAttemptId);

        await host.StopAsync();
        Assert.Equal(1, releaseCount);
        await Fails(TargetedIntakeProblem.HostUnavailable, scoped.Dispatch(Route, message));
        Assert.Single(store.Requests);
    }

    [Fact]
    public async Task RejectsStartupWithMismatchedOrAlreadyBoundDispatcher()
    {
        var store = new Intake();
        var route = Registration();
        var dispatcher = new CheckedTargetedDispatcher<Message, Unit>("app", route, store);
        var wrong = new CheckedApplicationHost<IProvider, Message, Unit>();
        var first = new CheckedApplicationHost<IProvider, Message, Unit>();
        var duplicate = new CheckedApplicationHost<IProvider, Message, Unit>();
        var opens = 0;
        var provider = new Provider();
        Task<HostStartupFailure?> Start(CheckedApplicationHost<IProvider, Message, Unit> host, string target) =>
            host.StartAsync(provider, supplied => new(target, "Provider", supplied, false, (instance, _) => instance,
                (_, _) => Task.FromResult(new Unit())), Settings(), "default", [], (supplied, _, _) =>
                {
                    Interlocked.Increment(ref opens);
                    return ValueTask.FromResult(new OpenedHostProvider<IProvider>(supplied, () => ValueTask.CompletedTask));
                }, dispatcher: dispatcher);

        Assert.Equal(HostStartupFailureKind.Registration, (await Start(wrong, "Demo.Other"))?.Kind);
        Assert.Equal(0, store.Validations);
        Assert.Null(await Start(first, Target));
        Assert.Equal(HostStartupFailureKind.Registration, (await Start(duplicate, Target))?.Kind);
        Assert.Equal(1, opens);
        Assert.False(wrong.IsReady);
        Assert.False(duplicate.IsReady);
        await first.StopAsync();
        await wrong.StopAsync();
        await duplicate.StopAsync();
    }

    [Fact]
    public async Task DrainsAStartedSubmissionBeforeReleasingTheProvider()
    {
        var entered = Barrier();
        using var releaseCommit = new ManualResetEventSlim();
        var store = new Intake
        {
            BeforeReturn = () =>
            {
                entered.SetResult();
                Assert.True(releaseCommit.Wait(TimeSpan.FromSeconds(10)));
            }
        };
        var registration = Registration();
        var dispatcher = new CheckedTargetedDispatcher<Message, Unit>("app", registration, store);
        var host = new CheckedApplicationHost<IProvider, Message, Unit>();
        var provider = new Provider();
        var released = false;
        Assert.Null(await host.StartAsync(provider, supplied => new(Target, "Provider", supplied, false,
            (instance, _) => instance, (_, _) => Task.FromResult(new Unit())), Settings(), "default", [],
            (supplied, _, _) => ValueTask.FromResult(new OpenedHostProvider<IProvider>(supplied, () =>
            {
                released = true;
                return ValueTask.CompletedTask;
            })), dispatcher: dispatcher));

        var message = new Message(1, "test", null);
        var caller = dispatcher.ForSubmission("id", registration);
        var inFlight = Task.Run(() => caller.Dispatch(Route, message));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var stopping = host.StopAsync();
        Assert.False(stopping.IsCompleted);
        Assert.False(released);
        await Fails(TargetedIntakeProblem.HostUnavailable, caller.Dispatch(Route, message));
        releaseCommit.Set();
        Assert.Equal(store.Invocation, (await inFlight).InvocationId);
        Assert.Equal(new HostShutdownResult(false, false), await stopping);
        Assert.True(released);
    }

    private static TargetedIntakeRoute<Message, Unit> Registration() => new(Target, "stable-target", "stable-default",
        TargetedJsonContract<Message>.Record("input-v1", MessageSchema, value => [value.Count, value.Label, value.Optional]),
        TargetedJsonContract<Unit>.Unit("result-v1"));

    private static ConfigurationRegistration Settings() => new(new([]), [new("default", null)], [], defaults: "{}"u8.ToArray());
    private static TaskCompletionSource Barrier() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task Fails(TargetedIntakeProblem problem, Task submission) =>
        Assert.Equal(problem, (await Assert.ThrowsAsync<TargetedIntakeException>(() => submission)).Problem);

    private sealed class Intake : ITargetedIntakeStore
    {
        internal readonly List<TargetedRequest> Requests = [];
        internal readonly Guid Invocation = Guid.NewGuid();
        internal int Validations;
        internal string? Selected;
        internal Action? BeforeReturn { get; init; }
        public TimeSpan RetentionHorizon => TimeSpan.FromHours(1);
        public void ValidateReady(string applicationId)
        {
            Assert.Equal("app", applicationId);
            Interlocked.Increment(ref Validations);
        }
        public Guid Accept(TargetedRequest request, Func<string?> selectDefault, TargetedParentFence? parent)
        {
            Requests.Add(request);
            Selected = selectDefault();
            BeforeReturn?.Invoke();
            return Invocation;
        }
    }

    private sealed record Message(long Count, string Label, int? Optional);
    private readonly record struct Unit;
    private interface IProvider;
    private sealed class Provider : IProvider;
}
