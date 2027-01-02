namespace DSharp.Runtime;

internal sealed record ScheduleLiveSelection(DateTimeOffset OriginalProgress, DateTimeOffset Progress,
    IReadOnlyList<DateTimeOffset> Occurrences);

// The caller supplies a continuously observed interval and drives this scan serially.
internal sealed class ScheduleLiveScan
{
    private readonly ScheduleCalendarCursor cursor;
    private readonly DateTimeOffset progress;
    private readonly DateTimeOffset cutoff;
    private readonly int batchLimit;
    private readonly List<DateTimeOffset> occurrences = [];
    private bool finished;

    internal ScheduleLiveScan(ScheduleCalendar calendar, DateTimeOffset progress, DateTimeOffset cutoff, int batchLimit)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchLimit);
        cursor = new ScheduleCalendarCursor(calendar, progress, cutoff);
        this.progress = progress;
        this.cutoff = cutoff;
        this.batchLimit = batchLimit;
    }

    // Null means the scan needs another step. Only completion returns a batch.
    internal ScheduleLiveSelection? Advance(int stepBudget, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stepBudget);
        if (finished)
            throw new InvalidOperationException("The live scan has already completed or been cancelled.");

        while (stepBudget-- > 0 && cursor.HasMore && occurrences.Count < batchLimit)
        {
            CheckCancellation(cancellationToken);
            if (cursor.Step() is { } instant)
                occurrences.Add(instant);
        }

        CheckCancellation(cancellationToken);
        if (occurrences.Count == batchLimit)
            return Complete(occurrences[^1]);
        return cursor.HasMore ? null : Complete(cutoff > progress ? cutoff : progress);
    }

    private ScheduleLiveSelection Complete(DateTimeOffset through)
    {
        finished = true;
        var selection = new ScheduleLiveSelection(progress, through, Array.AsReadOnly(occurrences.ToArray()));
        occurrences.Clear();
        return selection;
    }

    private void CheckCancellation(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            occurrences.Clear();
            finished = true;
            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
