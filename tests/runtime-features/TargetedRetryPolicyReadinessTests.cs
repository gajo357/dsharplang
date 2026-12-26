using System.Collections.Frozen;
using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests;

public sealed class TargetedRetryPolicyReadinessTests
{
    [Theory]
    [InlineData("stable-describe", true)]
    [InlineData("Module.Describe", false)]
    [InlineData("describe-v1", false)]
    public async Task ValidatesStableTargetIdsBeforeOpeningProviderOrAcceptingWork(string policyTarget, bool accepted)
    {
        var unit = TargetedJsonContract<Unit>.Unit("unit");
        var read = new TargetedIntakeRoute<Unit, int>("Module.Read", "stable-read", "read-v1", unit,
            TargetedJsonContract<int>.Scalar("integer"));
        var describe = new TargetedIntakeRoute<Unit, string>("Module.Describe", "stable-describe", "describe-v1", unit,
            TargetedJsonContract<string>.Scalar("text"));
        var store = new Intake(policyTarget);
        var dispatcher = new CheckedTargetedDispatcher("app", store,
            [new CheckedTargetedRoute<Unit, int>(read), new CheckedTargetedRoute<Unit, string>(describe)]);
        var host = new CheckedApplicationHost<IProvider>();
        var settings = new ConfigurationRegistration(new([]), [new("default", null)], [], defaults: "{}"u8.ToArray());
        var submission = dispatcher.ForRouteSubmission("submission", describe);
        ActorRoute<Unit, string> route = new(describe.LocalKey);
        var opened = false;
        var failure = await host.StartRoutesAsync(new Provider(), provider =>
        [
            new CheckedHostDeclaration<IProvider, Unit, int>(read.LocalKey, "Provider", provider, false,
                (resource, _) => resource, (_, _) => Task.FromResult(3)),
            new CheckedHostDeclaration<IProvider, Unit, string>(describe.LocalKey, "Provider", provider, false,
                (resource, _) => resource, (_, _) => Task.FromResult("ready"))
        ], settings, "default", [], (provider, _, _) =>
        {
            Assert.Equal(1, store.ValidationCount);
            opened = true;
            return ValueTask.FromResult(new OpenedHostProvider<IProvider>(provider, () => ValueTask.CompletedTask));
        }, dispatcher: dispatcher);

        try
        {
            Assert.Equal(1, store.ValidationCount);
            Assert.Equal(accepted, opened);
            Assert.Equal(accepted, host.IsReady);
            if (accepted)
            {
                Assert.Null(failure);
                Assert.Equal(store.InvocationId, (await submission.Dispatch(route, default)).InvocationId);
            }
            else
            {
                Assert.Equal(HostStartupFailureKind.Registration, failure?.Kind);
                var rejection = await Assert.ThrowsAsync<TargetedIntakeException>(() => submission.Dispatch(route, default));
                Assert.Equal(TargetedIntakeProblem.HostUnavailable, rejection.Problem);
            }
            Assert.Equal(accepted ? 1 : 0, store.AcceptanceCount);
        }
        finally { await host.StopAsync(); }
    }

    private sealed class Intake(string policyTarget) : ITargetedIntakeStore
    {
        internal Guid InvocationId { get; } = Guid.NewGuid();
        internal int ValidationCount { get; private set; }
        internal int AcceptanceCount { get; private set; }
        public TimeSpan RetentionHorizon => TimeSpan.FromDays(1);
        public void ValidateReady(string applicationId) => throw new InvalidOperationException("Target IDs are required.");

        public void ValidateReady(string applicationId, IReadOnlySet<string> publicTargetIds)
        {
            ValidationCount++;
            Assert.Equal("app", applicationId);
            Assert.IsAssignableFrom<FrozenSet<string>>(publicTargetIds);
            Assert.Equal(new[] { "stable-describe", "stable-read" }, publicTargetIds.Order(StringComparer.Ordinal));
            if (!publicTargetIds.Contains(policyTarget)) throw new InvalidOperationException("Unknown policy target.");
        }

        public Guid Accept(TargetedRequest request, Func<string?> selectImplementation, TargetedParentFence? parent)
        {
            Assert.Equal("stable-describe", request.RequestedTarget);
            Assert.Equal("describe-v1", selectImplementation());
            Assert.Null(parent);
            AcceptanceCount++;
            return InvocationId;
        }
    }

    private readonly record struct Unit;
    private interface IProvider;
    private sealed class Provider : IProvider;
}
