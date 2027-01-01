using System.Diagnostics.CodeAnalysis;

namespace DSharp.Runtime;

internal readonly record struct ScheduleCalendarIdentity(string CanonicalZone, ScheduleRuleArtifact? Artifact);

internal sealed class ScheduleCalendar
{
    private readonly NumericCronSchedule schedule;
    private readonly ScheduleZoneRules? zone;

    private ScheduleCalendar(NumericCronSchedule schedule, ScheduleZoneRules? zone, ScheduleCalendarIdentity identity)
    {
        this.schedule = schedule;
        this.zone = zone;
        Identity = identity;
    }

    internal ScheduleCalendarIdentity Identity { get; }

    internal static bool TryBind(NumericCronSchedule schedule, string? zoneName, ScheduleRuleSnapshot? snapshot,
        ScheduleCalendarIdentity? expected, [NotNullWhen(true)] out ScheduleCalendar? calendar)
    {
        calendar = null;
        ScheduleZoneRules? zone = null;
        var identity = new ScheduleCalendarIdentity("UTC", null);
        if (zoneName is not null)
        {
            if (snapshot is null || !snapshot.TryResolve(zoneName, out zone))
                return false;
            identity = new ScheduleCalendarIdentity(zone.Name, snapshot.Artifact);
        }
        if (expected is { } revision && revision != identity)
            return false;
        calendar = new ScheduleCalendar(schedule, zone, identity);
        return true;
    }

    internal bool MatchesInstant(DateTimeOffset instant)
    {
        if (zone is null)
            return schedule.MatchesUtcMinute(instant);
        if (instant.Offset != TimeSpan.Zero)
            return false;
        if (!zone.Covers(instant.UtcTicks))
            throw new ArgumentOutOfRangeException(nameof(instant), "The instant is outside the snapshot's supported coverage.");
        return zone.Matches(schedule, instant.UtcTicks);
    }
}
