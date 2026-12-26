using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests;

public sealed class MultipleTargetedAdmissionTests
{
    private static readonly TargetedIntakeRoute<Unit, int> Read = new("Read", "read", "reader",
        TargetedJsonContract<Unit>.Unit("unit"), TargetedJsonContract<int>.Scalar("integer"));
    private static readonly TargetedIntakeRoute<Unit, string> Describe = new("Describe", "describe", "description",
        TargetedJsonContract<Unit>.Unit("unit"), TargetedJsonContract<string>.Scalar("text"));
    private static readonly ConfigurationRegistration Settings = new(new([]), [new("default", null)], [],
        defaults: "{}"u8.ToArray());

    [Theory]
    [InlineData("missing")]
    [InlineData("extra")]
    [InlineData("wrong result")]
    public async Task InvalidBindingPrecedesStoreAndProviderWork(string problem)
    {
        CheckedTargetedRoute[] routes = problem switch
        {
            "missing" => [new CheckedTargetedRoute<Unit, int>(Read)],
            "extra" => [new CheckedTargetedRoute<Unit, int>(Read), new CheckedTargetedRoute<Unit, string>(Describe),
                new CheckedTargetedRoute<Unit, int>(new("Other", "other", "other-actor", Read.Input, Read.Result))],
            "wrong result" => [new CheckedTargetedRoute<Unit, int>(Read),
                new CheckedTargetedRoute<Unit, int>(new("Describe", "describe", "description", Read.Input, Read.Result))],
            _ => throw new ArgumentOutOfRangeException(nameof(problem))
        };
        var store = new Intake();
        var dispatcher = new CheckedTargetedDispatcher("app", store, routes);
        var host = new CheckedApplicationHost<IProvider>();
        var opens = 0;
        var failure = await host.StartRoutesAsync(new Provider(), Declarations, Settings, "default", [], (provider, _, _) =>
        {
            opens++;
            return ValueTask.FromResult(Open(provider));
        }, dispatcher: dispatcher);

        Assert.Equal(HostStartupFailureKind.Registration, failure?.Kind);
        Assert.Equal(0, store.Validations);
        Assert.Equal(0, opens);
        Assert.False(host.IsReady);
        await host.StopAsync();
    }

    [Fact]
    public void RejectsAmbiguousStableTargetAndContractIds()
    {
        var store = new Intake();
        var read = new CheckedTargetedRoute<Unit, int>(Read);
        var sharedTargetId = new CheckedTargetedRoute<Unit, string>(new("Describe", Read.TargetId,
            Describe.ImplementationId, Describe.Input, Describe.Result));
        var sharedContractId = new CheckedTargetedRoute<Unit, string>(new("Describe", Describe.TargetId,
            Describe.ImplementationId, Describe.Input, TargetedJsonContract<string>.Scalar(Read.Result.Id)));
        Assert.Throws<ArgumentException>(() => new CheckedTargetedDispatcher("app", store, [read, sharedTargetId]));
        Assert.Throws<ArgumentException>(() => new CheckedTargetedDispatcher("app", store, [read, sharedContractId]));
        Assert.Equal(0, store.Validations);
    }

    [Fact]
    public async Task CompleteBindingsAreReadyTogetherAndBelongToOneHost()
    {
        var store = new Intake();
        var routes = new CheckedTargetedRoute[] { new CheckedTargetedRoute<Unit, int>(Read), new CheckedTargetedRoute<Unit, string>(Describe) };
        var dispatcher = new CheckedTargetedDispatcher("app", store, routes);
        routes[1] = routes[0];
        var host = new CheckedApplicationHost<IProvider>();
        var other = new CheckedApplicationHost<IProvider>();
        var read = dispatcher.ForRouteSubmission("read-1", Read);
        var describe = dispatcher.ForRouteSubmission("describe-1", Describe);
        ActorRoute<Unit, int> readRoute = new(Read.LocalKey);
        ActorRoute<Unit, string> describeRoute = new(Describe.LocalKey);
        var openEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finishOpen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var timeout = TimeSpan.FromSeconds(15);
        var startup = host.StartRoutesAsync(new Provider(), Declarations, Settings, "default", [], async (provider, _, token) =>
        {
            openEntered.SetResult();
            await finishOpen.Task.WaitAsync(timeout, token);
            return Open(provider);
        }, dispatcher: dispatcher);
        await openEntered.Task.WaitAsync(timeout);
        await Reject(TargetedIntakeProblem.HostUnavailable, () => read.Dispatch(readRoute, default));
        await Reject(TargetedIntakeProblem.HostUnavailable, () => describe.Dispatch(describeRoute, default));
        finishOpen.SetResult();
        Assert.Null(await startup.WaitAsync(timeout));
        var reused = await other.StartRoutesAsync(new Provider(), Declarations, Settings, "default", [],
            (provider, _, _) => ValueTask.FromResult(Open(provider)), dispatcher: dispatcher);
        Assert.Equal(HostStartupFailureKind.Registration, reused?.Kind);
        Assert.False(other.IsReady);
        Assert.Equal(1, store.Validations);
        await Reject(TargetedIntakeProblem.UnknownTarget, () => describe.Dispatch(readRoute, default));
        Assert.NotEqual((await read.Dispatch(readRoute, default)).InvocationId,
            (await describe.Dispatch(describeRoute, default)).InvocationId);
        Assert.Equal(new[] { ("read", "reader"), ("describe", "description") }, store.Accepted);
        await host.StopAsync();
        await Reject(TargetedIntakeProblem.HostUnavailable, () => describe.Dispatch(describeRoute, default));
        await other.StopAsync();
    }

    private static IReadOnlyList<CheckedHostRegistration<IProvider>> Declarations(Provider provider) =>
    [
        new CheckedHostDeclaration<IProvider, Unit, int>(Read.LocalKey, "Provider", provider, false,
            (_, _) => throw new InvalidOperationException("Admission invoked an actor."), (_, _) => Task.FromResult(42)),
        new CheckedHostDeclaration<IProvider, Unit, string>(Describe.LocalKey, "Provider", provider, false,
            (_, _) => throw new InvalidOperationException("Admission invoked an actor."), (_, _) => Task.FromResult("forty-two"))
    ];

    private static OpenedHostProvider<IProvider> Open(Provider provider) => new(provider, () => ValueTask.CompletedTask);

    private static async Task Reject(TargetedIntakeProblem expected, Func<Task> submission) =>
        Assert.Equal(expected, (await Assert.ThrowsAsync<TargetedIntakeException>(submission)).Problem);

    private sealed class Intake : ITargetedIntakeStore
    {
        internal readonly List<(string Target, string Selected)> Accepted = [];
        internal int Validations;
        public TimeSpan RetentionHorizon => TimeSpan.FromHours(1);
        public void ValidateReady(string applicationId) { Assert.Equal("app", applicationId); Validations++; }
        public Guid Accept(TargetedRequest request, Func<string?> selectImplementation, TargetedParentFence? parent)
        {
            Assert.Null(parent);
            Accepted.Add((request.RequestedTarget, Assert.IsType<string>(selectImplementation())));
            return Guid.NewGuid();
        }
    }

    private readonly record struct Unit;
    private interface IProvider;
    private sealed class Provider : IProvider;
}
