namespace DSharp.Runtime;

internal interface ICheckedPublicationIntakeStore : ITargetedIntakeStore
{
    PublicationAcceptResult AcceptPublication(PublicationRequest request, Func<PublicationIntent[]> selectIntents);
}

internal enum CheckedPublicationProblem
{
    HostUnavailable, InvalidPayload, IncompatibleContract, UnavailableRoute, PredicateFault,
    Conflict, StoreUnavailable, AcknowledgementUnknown
}

internal class PublicationStoreUncertainException(Exception cause)
    : InvalidOperationException("Publication acknowledgement is uncertain. Retry the same submission.", cause);

internal sealed class CheckedPublicationException(CheckedPublicationProblem problem, string? subscriptionId = null)
    : Exception($"Publication admission failed: {problem}.")
{
    internal CheckedPublicationProblem Problem { get; } = problem;
    internal string? SubscriptionId { get; } = subscriptionId;
}
