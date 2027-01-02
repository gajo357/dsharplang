namespace DSharp.Runtime;

// One step enters a rule segment or examines one whole civil minute.
internal sealed class ScheduleCalendarCursor
{
    private readonly ScheduleCalendar calendar;
    private readonly long cutoffUtcTick;
    private long nextUtcTick;
    private long segmentLastTick = -1;

    internal ScheduleCalendarCursor(ScheduleCalendar calendar, DateTimeOffset progress, DateTimeOffset cutoff)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        RequireUtc(progress, nameof(progress));
        RequireUtc(cutoff, nameof(cutoff));
        this.calendar = calendar;
        cutoffUtcTick = cutoff.UtcTicks;
        nextUtcTick = progress.UtcTicks + 1;
        if (HasMore)
            calendar.EnsureCoverage(nextUtcTick, cutoffUtcTick);
    }

    internal bool HasMore => nextUtcTick <= cutoffUtcTick;

    // The caller checks HasMore before spending a step.
    internal DateTimeOffset? Step()
    {
        if (nextUtcTick > segmentLastTick)
        {
            var segment = calendar.SegmentAt(nextUtcTick);
            segmentLastTick = segment.LastUtcTick;
            var civilRemainder = (nextUtcTick + segment.OffsetTicks) % TimeSpan.TicksPerMinute;
            if (civilRemainder != 0)
                nextUtcTick = Math.Min(nextUtcTick + TimeSpan.TicksPerMinute - civilRemainder, segmentLastTick + 1);
            return null;
        }

        var instant = new DateTimeOffset(nextUtcTick, TimeSpan.Zero);
        nextUtcTick = Math.Min(nextUtcTick + TimeSpan.TicksPerMinute, segmentLastTick + 1);
        return calendar.MatchesInstant(instant) ? instant : null;
    }

    private static void RequireUtc(DateTimeOffset instant, string parameterName)
    {
        if (instant.Offset != TimeSpan.Zero)
            throw new ArgumentException("A UTC instant is required.", parameterName);
    }
}
