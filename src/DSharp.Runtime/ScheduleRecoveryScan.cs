namespace DSharp.Runtime;

internal sealed class ScheduleRecoveryPolicy
{
    private ScheduleRecoveryPolicy(int retainedCount, TimeSpan maximumAge)
    {
        RetainedCount = retainedCount;
        MaximumAge = maximumAge;
    }

    internal static ScheduleRecoveryPolicy Skip { get; } = new(0, TimeSpan.Zero);
    internal static ScheduleRecoveryPolicy RunOnce { get; } = new(1, TimeSpan.MaxValue);

    internal int RetainedCount { get; }
    internal TimeSpan MaximumAge { get; }

    internal static ScheduleRecoveryPolicy CatchUp(int maximumCount, TimeSpan maximumAge)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCount);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maximumAge, TimeSpan.Zero);
        return new ScheduleRecoveryPolicy(maximumCount, maximumAge);
    }
}

internal sealed record ScheduleRecoverySelection(DateTimeOffset OriginalProgress, DateTimeOffset Progress,
    IReadOnlyList<DateTimeOffset> Occurrences, long DiscardedCount);

// The caller drives a scan serially and starts a new scan if the committed base changes.
internal sealed class ScheduleRecoveryScan
{
    private readonly ScheduleCalendar calendar;
    private readonly ScheduleRecoveryPolicy policy;
    private readonly DateTimeOffset progress;
    private readonly DateTimeOffset cutoff;
    private readonly Queue<DateTimeOffset> retained = new();
    private long nextUtcTick;
    private long segmentLastTick = -1;
    private long matchCount;
    private bool finished;

    internal ScheduleRecoveryScan(ScheduleCalendar calendar, ScheduleRecoveryPolicy policy,
        DateTimeOffset progress, DateTimeOffset cutoff)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        ArgumentNullException.ThrowIfNull(policy);
        RequireUtc(progress, nameof(progress));
        RequireUtc(cutoff, nameof(cutoff));
        this.calendar = calendar;
        this.policy = policy;
        this.progress = progress;
        this.cutoff = cutoff;
        nextUtcTick = progress.UtcTicks + 1;
        if (nextUtcTick <= cutoff.UtcTicks)
            calendar.EnsureCoverage(nextUtcTick, cutoff.UtcTicks);
    }

    // Null means the scan needs another step. Only completion returns a batch.
    internal ScheduleRecoverySelection? Advance(int stepBudget, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stepBudget);
        if (finished)
            throw new InvalidOperationException("The recovery scan has already completed or been cancelled.");

        while (stepBudget-- > 0 && nextUtcTick <= cutoff.UtcTicks)
        {
            CheckCancellation(cancellationToken);
            if (nextUtcTick > segmentLastTick)
                EnterSegment();
            else
                ExamineCandidate();
        }

        CheckCancellation(cancellationToken);
        if (nextUtcTick <= cutoff.UtcTicks)
            return null;

        finished = true;
        var selection = new ScheduleRecoverySelection(progress, cutoff > progress ? cutoff : progress,
            Array.AsReadOnly(retained.ToArray()), matchCount - retained.Count);
        retained.Clear();
        return selection;
    }

    private void EnterSegment()
    {
        var segment = calendar.SegmentAt(nextUtcTick);
        segmentLastTick = segment.LastUtcTick;
        var civilRemainder = (nextUtcTick + segment.OffsetTicks) % TimeSpan.TicksPerMinute;
        if (civilRemainder != 0)
            nextUtcTick = Math.Min(nextUtcTick + TimeSpan.TicksPerMinute - civilRemainder, segmentLastTick + 1);
    }

    private void ExamineCandidate()
    {
        var instant = new DateTimeOffset(nextUtcTick, TimeSpan.Zero);
        nextUtcTick = Math.Min(nextUtcTick + TimeSpan.TicksPerMinute, segmentLastTick + 1);
        if (!calendar.MatchesInstant(instant))
            return;

        matchCount++;
        if (policy.RetainedCount == 0 || cutoff - instant > policy.MaximumAge)
            return;
        if (retained.Count == policy.RetainedCount)
            retained.Dequeue();
        retained.Enqueue(instant);
    }

    private void CheckCancellation(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            retained.Clear();
            finished = true;
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    private static void RequireUtc(DateTimeOffset instant, string parameterName)
    {
        if (instant.Offset != TimeSpan.Zero)
            throw new ArgumentException("A UTC instant is required.", parameterName);
    }
}
