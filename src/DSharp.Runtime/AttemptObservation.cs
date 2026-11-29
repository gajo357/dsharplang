namespace DSharp.Runtime;

// Internal per-attempt evidence only. Callers choose cancellation, retry,
// persistence and public error policy; exception objects are not serialized.
internal sealed class AttemptObservation<TResult>
{
    private readonly TResult? result;

    internal AttemptObservation(bool hasResult, TResult? result, Exception? setupException,
        Exception? handleException, Exception? cleanupException)
    {
        HasResult = hasResult;
        this.result = result;
        SetupException = setupException;
        HandleException = handleException;
        CleanupException = cleanupException;
    }

    internal bool HasResult { get; }
    internal TResult Result => HasResult ? result! : throw new InvalidOperationException("The Handle did not produce a result.");
    internal Exception? SetupException { get; }
    internal Exception? HandleException { get; }
    internal Exception? CleanupException { get; }
}
