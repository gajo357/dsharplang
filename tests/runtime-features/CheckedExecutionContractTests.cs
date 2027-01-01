using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests;

public sealed class CheckedExecutionContractTests
{
    [Fact]
    public async Task ReadyHostRetainsTheInputIdentityAndTargetedContractPairSeparately()
    {
        var host = new CheckedApplicationHost<IProvider>();
        var provider = new Provider();
        var store = new Intake();
        var input = TargetedJsonContract<Signal>.Unit("signal-v1");
        var result = TargetedJsonContract<int>.Scalar("result-v1");
        var route = new TargetedIntakeRoute<Signal, int>("Default", "target", "default", input, result);
        var dispatcher = new CheckedTargetedDispatcher("bound-app", store, [new CheckedTargetedRoute<Signal, int>(route)]);
        var declaration = new CheckedHostDeclaration<IProvider, Signal, int>("Default", "Resources", provider,
            false, (_, _) => new Handler(), (_, _) => Task.FromResult(42))
        {
            DefaultActorType = typeof(Handler)
        };
        var settings = new ConfigurationRegistration(new JsonScalarRecordSchema([]), [new("test", null)], [], defaults: "{}"u8.ToArray());

        try
        {
            Assert.Null(await host.StartRoutesAsync(provider, _ => [declaration], settings, "test", [],
                (value, _, _) => ValueTask.FromResult(new OpenedHostProvider<IProvider>(value, () => ValueTask.CompletedTask)),
                dispatcher: dispatcher));

            Assert.True(await host.TryRunTargetedAsync(store, async execution =>
            {
                var binding = execution["target"];
                Assert.True(binding.InputContract.Matches(input.Metadata.Bytes));
                Assert.False(binding.InputContract.Matches(result.Metadata.Bytes));
                Assert.Equal(route.ContractMetadata.ToArray(), binding.ContractMetadata.ToArray());
                var attempt = await binding.Implementations["default"]("{}"u8.ToArray(), CancellationToken.None);
                Assert.True(attempt.HasResult);
                Assert.Equal("42"u8.ToArray(), attempt.Result!.Payload);
                Assert.Equal(result.Metadata.Bytes, attempt.Result.ContractMetadata);
                return true;
            }, unavailable: false));
        }
        finally { await host.StopAsync(); }
    }

    private sealed class Intake : ITargetedIntakeStore
    {
        public TimeSpan RetentionHorizon => TimeSpan.FromDays(1);
        public void ValidateReady(string applicationId) => Assert.Equal("bound-app", applicationId);
        public Guid Accept(TargetedRequest request, Func<string?> selectImplementation, TargetedParentFence? parent) =>
            throw new InvalidOperationException("Only the execution binding is exercised.");
    }

    private interface IProvider;
    private sealed class Provider : IProvider;
    private sealed class Handler;
    private readonly record struct Signal;
}
