using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests;

public sealed class CheckedPublicationAdmissionTests
{
    private static readonly JsonScalarRecordSchema Schema = new([new("amount", JsonRecordFieldKind.Integer)]);
    private static readonly ConfigurationRegistration Settings =
        new(Schema, [new("test", null)], [], defaults: """{"amount":0}"""u8.ToArray());

    [Fact]
    public async Task PassesExactUnitContractAndDeferredStableSelectionToTheOwnedStore()
    {
        var host = new CheckedApplicationHost<IProvider>();
        var provider = new Provider();
        var store = new RecordingStore();
        var input = TargetedJsonContract<Signal>.Unit("signal");
        var visits = 0;
        var declaration = new CheckedHostDeclaration<IProvider, Signal, int>("Default", "Provider", provider,
            false, static (_, _) => throw new InvalidOperationException(), static (_, _) => throw new InvalidOperationException())
        {
            DefaultActorType = typeof(Fallback),
            Subscriptions = [new("signal-received", "Default", typeof(Signal))],
            SubscriptionInput = input,
            Specializations = [new("Special", typeof(Special), []) { CanHandle = (Func<Signal, bool>)(_ => { visits++; return true; }) }]
        };
        var route = new TargetedIntakeRoute<Signal, int>("Default", "durable-target", "durable-default", input,
            TargetedJsonContract<int>.Scalar("integer"));
        var binding = new CheckedTargetedRoute<Signal, int>(route, new Dictionary<Type, string> { [typeof(Special)] = "durable-special" });
        var dispatcher = new CheckedTargetedDispatcher("checked-app", store, [binding]);

        try
        {
            var unavailable = Assert.Throws<CheckedPublicationException>(() => host.AcceptPublication(store, "notice", input, new Signal()));
            Assert.Equal(CheckedPublicationProblem.HostUnavailable, unavailable.Problem);
            Assert.Null(await host.StartRoutesAsync(provider, _ => [declaration], Settings, "test", [],
                (value, _, _) => ValueTask.FromResult(new OpenedHostProvider<IProvider>(value, () => ValueTask.CompletedTask)),
                dispatcher: dispatcher));

            store.BeforeSelect = () => Assert.Equal(0, visits);
            var accepted = host.AcceptPublication(store, "notice", input, new Signal());
            Assert.Equal(1, visits);
            Assert.Equal(PublicationAcceptKind.Created, accepted.Kind);
            var retained = Assert.IsType<PublicationRecord>(accepted.Record);
            Assert.Equal("checked-app", retained.Request.ApplicationId);
            Assert.Equal("notice", retained.Request.SubmissionId);
            Assert.Equal("{}"u8.ToArray(), retained.Request.Payload);
            Assert.Equal(input.Metadata.Bytes, retained.Request.ContractMetadata);
            Assert.Equal(new PublicationIntent("signal-received", "durable-target", "durable-special"), Assert.Single(retained.Intents));

            var retry = host.AcceptPublication(store, "notice", input, new Signal());
            Assert.Equal(PublicationAcceptKind.Existing, retry.Kind);
            Assert.Same(retained, retry.Record);
            Assert.Equal(1, visits);
        }
        finally { await host.StopAsync(); }
    }

    private sealed class RecordingStore : ICheckedPublicationIntakeStore
    {
        private PublicationRecord? record;
        internal Action? BeforeSelect { get; set; }
        public TimeSpan RetentionHorizon => TimeSpan.FromDays(1);
        public void ValidateReady(string applicationId) => Assert.Equal("checked-app", applicationId);
        public Guid Accept(TargetedRequest request, Func<string?> selectImplementation, TargetedParentFence? parent) =>
            throw new InvalidOperationException("Publication used the targeted store operation.");

        public PublicationAcceptResult AcceptPublication(PublicationRequest request, Func<PublicationIntent[]> selectIntents)
        {
            if (record is not null)
                return record.Request.SameRequest(request) ? new(PublicationAcceptKind.Existing, record)
                    : new(PublicationAcceptKind.Conflict, null);
            BeforeSelect?.Invoke();
            record = new(request, Guid.NewGuid(), selectIntents());
            return new(PublicationAcceptKind.Created, record);
        }
    }

    private interface IProvider;
    private sealed class Provider : IProvider;
    private sealed class Fallback;
    private sealed class Special;
    private readonly record struct Signal;
}
