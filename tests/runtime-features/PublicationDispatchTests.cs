using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests;

public sealed class PublicationDispatchTests
{
    private static readonly MessageContract<Signal> Message = new("Demo.Signal");
    private static readonly TargetedJsonContract<Signal> Input = TargetedJsonContract<Signal>.Unit("signal-v1");
    private static readonly TargetedIntakeRoute<Signal, int> Route = new("Receive", "receiver", "default",
        Input, TargetedJsonContract<int>.Scalar("integer"));
    private static readonly ConfigurationRegistration Settings =
        new(new([]), [new("test", null)], [], defaults: "{}"u8.ToArray());

    [Fact]
    public async Task PublishesOnlyTheScopedTypeAndKeyThroughTheReadyHost()
    {
        var store = new RecordingStore();
        var dispatcher = new CheckedTargetedDispatcher("app", store, [new CheckedTargetedRoute<Signal, int>(Route)]);
        var scoped = dispatcher.ForPublicationSubmission("notice", Message, Input);

        await Refuses(CheckedPublicationProblem.HostUnavailable, scoped.Publish(Message, default));
        await Assert.ThrowsAsync<TargetedIntakeException>(() => dispatcher.Publish(Message, default));
        var host = new CheckedApplicationHost<IProvider>();
        try
        {
            await Start(host, dispatcher);
            await Refuses(CheckedPublicationProblem.IncompatibleContract,
                scoped.Publish(new MessageContract<Signal>("Other.Signal"), default));
            await Refuses(CheckedPublicationProblem.IncompatibleContract,
                scoped.Publish(new MessageContract<int>(Message.Key), 42));
            var target = new ActorRoute<Signal, int>(Route.LocalKey);
            await Assert.ThrowsAsync<TargetedIntakeException>(() => scoped.Dispatch(target, default));
            await Assert.ThrowsAsync<TargetedIntakeException>(() => scoped.Invoke(target, default));
            Assert.Null(store.Record);

            var receipt = await scoped.Publish(new MessageContract<Signal>(Message.Key), default);
            Assert.Equal(RecordingStore.Id, receipt.PublicationId);
            var stored = Assert.IsType<PublicationRecord>(store.Record);
            Assert.Equal("notice", stored.Request.SubmissionId);
            Assert.Equal(Input.Metadata.Bytes, stored.Request.ContractMetadata);
            Assert.Equal(new PublicationIntent("notice-received", Route.TargetId, Route.ImplementationId),
                Assert.Single(stored.Intents));
            Assert.Equal(receipt.PublicationId, (await scoped.Publish(Message, default)).PublicationId);
        }
        finally { await host.StopAsync(); }

        await Refuses(CheckedPublicationProblem.HostUnavailable, scoped.Publish(Message, default));
    }

    [Fact]
    public async Task DistinguishesUncertainAcknowledgementFromRefusedReuse()
    {
        var store = new RecordingStore { LoseAcknowledgement = true };
        var dispatcher = new CheckedTargetedDispatcher("app", store, [new CheckedTargetedRoute<Signal, int>(Route)]);
        var scoped = dispatcher.ForPublicationSubmission("notice", Message, Input);
        var host = new CheckedApplicationHost<IProvider>();
        try
        {
            await Start(host, dispatcher);
            var failure = await Refuses(CheckedPublicationProblem.AcknowledgementUnknown, scoped.Publish(Message, default));
            Assert.Null(failure.InnerException);
            Assert.DoesNotContain("private detail", failure.ToString());
            Assert.Equal(RecordingStore.Id, (await scoped.Publish(Message, default)).PublicationId);

            var incompatible = dispatcher.ForPublicationSubmission("notice", Message, TargetedJsonContract<Signal>.Unit("other"));
            await Refuses(CheckedPublicationProblem.Conflict, incompatible.Publish(Message, default));
        }
        finally { await host.StopAsync(); }
    }

    private static async Task<CheckedPublicationException> Refuses(CheckedPublicationProblem problem, Task<PublicationReceipt> task)
    {
        var failure = await Assert.ThrowsAsync<CheckedPublicationException>(() => task);
        Assert.Equal(problem, failure.Problem);
        return failure;
    }

    private static async Task Start(CheckedApplicationHost<IProvider> host, CheckedTargetedDispatcher dispatcher)
    {
        var provider = new Provider();
        var declaration = new CheckedHostDeclaration<IProvider, Signal, int>(Route.LocalKey, "Provider", provider, false,
            static (_, _) => throw new InvalidOperationException("Publication constructed an actor."),
            static (_, _) => throw new InvalidOperationException("Publication invoked an actor."))
        {
            DefaultActorType = typeof(Receiver),
            Subscriptions = [new("notice-received", Route.LocalKey, typeof(Signal))],
            SubscriptionInput = Input
        };
        Assert.Null(await host.StartRoutesAsync(provider, _ => [declaration], Settings, "test", [],
            (value, _, _) => ValueTask.FromResult(new OpenedHostProvider<IProvider>(value, () => ValueTask.CompletedTask)),
            dispatcher: dispatcher));
    }

    private sealed class RecordingStore : ICheckedPublicationIntakeStore
    {
        internal static readonly Guid Id = Guid.Parse("170e107c-3545-4cb1-8541-1a97161fa025");
        internal PublicationRecord? Record { get; private set; }
        internal bool LoseAcknowledgement { get; init; }
        public TimeSpan RetentionHorizon => TimeSpan.FromDays(1);
        public void ValidateReady(string applicationId) => Assert.Equal("app", applicationId);
        public Guid Accept(TargetedRequest request, Func<string?> selectImplementation, TargetedParentFence? parent) =>
            throw new InvalidOperationException("Publication used targeted acceptance.");

        public PublicationAcceptResult AcceptPublication(PublicationRequest request, Func<PublicationIntent[]> selectIntents)
        {
            if (Record is not null)
                return Record.Request.SameRequest(request) ? new(PublicationAcceptKind.Existing, Record)
                    : new(PublicationAcceptKind.Conflict, null);

            Record = new(request, Id, selectIntents());
            if (LoseAcknowledgement)
                throw new PublicationStoreUncertainException(new IOException("private detail"));
            return new(PublicationAcceptKind.Created, Record);
        }
    }

    private interface IProvider;
    private sealed class Provider : IProvider;
    private sealed class Receiver;
    private readonly record struct Signal;
}
