using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests;

public sealed class CheckedSpecializedIntakeTests
{
    private const string Target = "Demo.Fallback";
    private static readonly ConfigurationRegistration Settings = new(
        new([]), [new("default", null)], [], defaults: "{}"u8.ToArray());
    private static readonly TargetedIntakeRoute<Unit, int> Route = new(Target, "target", "fallback-id",
        TargetedJsonContract<Unit>.Unit("input"), TargetedJsonContract<int>.Scalar("result"));

    [Fact]
    public async Task RejectsIncompleteAmbiguousAndUncheckedRoutesBeforeOpening()
    {
        (Dictionary<Type, string> Ids, bool HasPredicates)[] invalid =
        [
            (new() { [typeof(First)] = "first-id" }, true),
            (new() { [typeof(First)] = "first-id", [typeof(Fallback)] = "extra-id" }, true),
            (new() { [typeof(First)] = "first-id", [typeof(Second)] = "first-id" }, true),
            (new() { [typeof(First)] = "fallback-id", [typeof(Second)] = "second-id" }, true),
            (new() { [typeof(First)] = "first-id", [typeof(Second)] = "second-id" }, false)
        ];
        foreach (var (ids, checkedPredicates) in invalid)
        {
            var host = new CheckedApplicationHost<IProvider, Unit, int>();
            var store = new Intake();
            var opens = 0;
            var dispatcher = new CheckedTargetedDispatcher<Unit, int>("app", Route, store, ids);
            Func<Unit, bool>? predicate = checkedPredicates ? _ => true : null;
            var failure = await Start(host, dispatcher, predicate, () => opens++);
            Assert.Equal(HostStartupFailureKind.Registration, failure?.Kind);
            Assert.Equal(0, store.Validations);
            Assert.Equal(0, opens);
            Assert.False(host.IsReady);
            await host.StopAsync();
        }
    }

    [Fact]
    public async Task DrainsAnAdmittedSelectionWithItsOriginalFrozenIdentitiesDuringShutdown()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var select = new ManualResetEventSlim();
        var store = new Intake
        {
            BeforeSelection = () =>
            {
                entered.SetResult();
                Assert.True(select.Wait(TimeSpan.FromSeconds(15)));
            }
        };
        var ids = new Dictionary<Type, string> { [typeof(First)] = "first-id", [typeof(Second)] = "second-id" };
        var dispatcher = new CheckedTargetedDispatcher<Unit, int>("app", Route, store, ids);
        ids[typeof(First)] = "modified-after-construction";
        var host = new CheckedApplicationHost<IProvider, Unit, int>();
        var visits = 0;
        var releases = 0;
        Assert.Null(await Start(host, dispatcher, _ => ++visits == 1, () => { }, () => releases++));
        var caller = dispatcher.ForSubmission("operation", Route);
        var submission = Task.Run(() => caller.Dispatch(new ActorRoute<Unit, int>(Target), new Unit()));
        Task<HostShutdownResult>? stopping = null;
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(15));
            stopping = host.StopAsync();
            Assert.False(stopping.IsCompleted);
            Assert.Equal(0, releases);
            var rejected = await Assert.ThrowsAsync<TargetedIntakeException>(() =>
                caller.Dispatch(new ActorRoute<Unit, int>(Target), new Unit()));
            Assert.Equal(TargetedIntakeProblem.HostUnavailable, rejected.Problem);
        }
        finally { select.Set(); }
        Assert.Equal(store.Invocation, (await submission).InvocationId);
        Assert.Equal(new HostShutdownResult(false, false), await stopping!);
        Assert.Equal("first-id", store.Selection);
        Assert.Equal(1, visits);
        Assert.Equal(1, releases);
        Assert.Equal(1, store.Validations);
    }

    private static Task<HostStartupFailure?> Start(CheckedApplicationHost<IProvider, Unit, int> host,
        IActorDispatcher dispatcher, Func<Unit, bool>? predicate, Action onOpen, Action? onRelease = null) =>
        host.StartAsync(new Provider(), supplied => new(Target, "Provider", supplied, false, null, null)
        {
            DefaultActorType = typeof(Fallback),
            Specializations =
            [
                new("Demo.First", typeof(First), []) { CanHandle = predicate },
                new("Demo.Second", typeof(Second), []) { CanHandle = predicate }
            ]
        }, Settings, "default", [], (supplied, _, _) =>
        {
            onOpen();
            return ValueTask.FromResult(new OpenedHostProvider<IProvider>(supplied, () =>
            {
                onRelease?.Invoke();
                return ValueTask.CompletedTask;
            }));
        }, dispatcher: dispatcher);

    private sealed class Intake : ITargetedIntakeStore
    {
        internal Guid Invocation { get; } = Guid.NewGuid();
        internal Action? BeforeSelection { get; init; }
        internal string? Selection { get; private set; }
        internal int Validations { get; private set; }
        public TimeSpan RetentionHorizon => TimeSpan.FromDays(1);
        public void ValidateReady(string applicationId) => Validations++;
        public Guid Accept(TargetedRequest request, Func<string?> selectImplementation, TargetedParentFence? parent)
        {
            BeforeSelection?.Invoke();
            Selection = selectImplementation();
            return Invocation;
        }
    }

    private readonly record struct Unit;
    private interface IProvider;
    private sealed class Provider : IProvider;
    private sealed class Fallback;
    private sealed class First;
    private sealed class Second;
}
