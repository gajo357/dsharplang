namespace DSharp.Runtime;

// Snapshot of the selected volatile claim, for caller-owned per-attempt scope
// construction. It neither grants authority nor establishes live ownership.
internal sealed record AttemptInvocationContext(
    string ApplicationId,
    Guid InvocationId,
    Guid AttemptId,
    string RequestedTarget,
    string SelectedImplementation,
    string? ParentInvocationId,
    string? ParentAttemptId);
