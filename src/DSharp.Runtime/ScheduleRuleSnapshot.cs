using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace DSharp.Runtime;

internal readonly record struct ScheduleOffsetTransition(DateTimeOffset EffectiveAtUtc, int OffsetSeconds);

internal sealed record ScheduleZoneData(string Name, DateTimeOffset CoveredUntilUtc,
    IReadOnlyList<ScheduleOffsetTransition> Transitions);

internal readonly record struct ScheduleRuleArtifact(string SourceRelease, string Fingerprint);

internal sealed class ScheduleRuleSnapshot
{
    private readonly FrozenDictionary<string, ScheduleZoneRules> names;

    internal ScheduleRuleSnapshot(string sourceRelease, IEnumerable<ScheduleZoneData> zoneData,
        IEnumerable<KeyValuePair<string, string>> aliases)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceRelease);
        var zones = new Dictionary<string, ScheduleZoneRules>(StringComparer.Ordinal);
        foreach (var zone in zoneData)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(zone.Name);
            zones.Add(zone.Name, new ScheduleZoneRules(zone));
        }
        if (zones.Count == 0)
            throw new ArgumentException("At least one canonical zone is required.", nameof(zoneData));

        var aliasMap = new Dictionary<string, string>(StringComparer.Ordinal);
        var allNames = new Dictionary<string, ScheduleZoneRules>(zones, StringComparer.Ordinal);
        foreach (var (alias, canonical) in aliases)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(alias);
            if (!zones.TryGetValue(canonical, out var rules) || !allNames.TryAdd(alias, rules))
                throw new ArgumentException("Aliases must be distinct and target canonical zones.", nameof(aliases));
            aliasMap.Add(alias, canonical);
        }

        names = allNames.ToFrozenDictionary(StringComparer.Ordinal);
        Artifact = new ScheduleRuleArtifact(sourceRelease, Fingerprint(sourceRelease, zones, aliasMap));
    }

    internal ScheduleRuleArtifact Artifact { get; }

    internal bool TryResolve(string name, [NotNullWhen(true)] out ScheduleZoneRules? zone) =>
        names.TryGetValue(name, out zone);

    private static string Fingerprint(string sourceRelease, Dictionary<string, ScheduleZoneRules> zones,
        Dictionary<string, string> aliases)
    {
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes, new UTF8Encoding(false, true), leaveOpen: true);
        writer.Write("DSharp schedule rule snapshot v1");
        writer.Write(sourceRelease);
        writer.Write(zones.Count);
        foreach (var (_, rules) in zones.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            rules.WriteFingerprintData(writer);
        writer.Write(aliases.Count);
        foreach (var (alias, canonical) in aliases.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            writer.Write(alias);
            writer.Write(canonical);
        }
        writer.Flush();
        return Convert.ToHexString(SHA256.HashData(bytes.GetBuffer().AsSpan(0, checked((int)bytes.Length))));
    }
}

internal sealed class ScheduleZoneRules
{
    // TZif's recommended offset range. The difference bounds every possible
    // separation between two UTC mappings of the same civil time.
    private const int MinimumOffsetSeconds = -89_999;
    private const int MaximumOffsetSeconds = 93_599;
    private const long MappingSpreadTicks = (MaximumOffsetSeconds - MinimumOffsetSeconds) * TimeSpan.TicksPerSecond;
    private readonly ScheduleOffsetTransition[] transitions;
    private readonly long coveredUntilTicks;

    internal ScheduleZoneRules(ScheduleZoneData zone)
    {
        Name = zone.Name;
        transitions = zone.Transitions.ToArray();
        coveredUntilTicks = zone.CoveredUntilUtc.UtcTicks;
        if (transitions.Length == 0 || !IsUtcSecond(zone.CoveredUntilUtc))
            throw new ArgumentException("Rule coverage requires UTC bounds and at least one offset.", nameof(zone));

        long previousTicks = -1;
        foreach (var transition in transitions)
        {
            var ticks = transition.EffectiveAtUtc.UtcTicks;
            if (!IsUtcSecond(transition.EffectiveAtUtc) || ticks <= previousTicks || ticks >= coveredUntilTicks ||
                transition.OffsetSeconds is < MinimumOffsetSeconds or > MaximumOffsetSeconds)
                throw new ArgumentException("Transitions must be ordered UTC seconds with supported offsets.", nameof(zone));
            previousTicks = ticks;
        }
        if (coveredUntilTicks - transitions[0].EffectiveAtUtc.UtcTicks <= 2 * MappingSpreadTicks)
            throw new ArgumentException("Rule coverage must leave room to resolve folds at both edges.", nameof(zone));
    }

    internal string Name { get; }

    internal bool Covers(long utcTicks) =>
        utcTicks >= transitions[0].EffectiveAtUtc.UtcTicks + MappingSpreadTicks &&
        utcTicks < coveredUntilTicks - MappingSpreadTicks;

    internal ScheduleCalendarSegment SegmentAt(long utcTicks)
    {
        var index = FindSegment(utcTicks);
        var end = index + 1 < transitions.Length ? transitions[index + 1].EffectiveAtUtc.UtcTicks : coveredUntilTicks;
        return new ScheduleCalendarSegment(end - 1, transitions[index].OffsetSeconds * TimeSpan.TicksPerSecond);
    }

    internal bool Matches(NumericCronSchedule schedule, long utcTicks)
    {
        var index = FindSegment(utcTicks);
        var civilTicks = utcTicks + transitions[index].OffsetSeconds * TimeSpan.TicksPerSecond;
        if (!schedule.MatchesCivilMinute(new DateTime(civilTicks)))
            return false;

        while (index > 0)
        {
            var end = transitions[index].EffectiveAtUtc.UtcTicks;
            if (end <= utcTicks - MappingSpreadTicks)
                break;

            var earlier = transitions[--index];
            var candidate = civilTicks - earlier.OffsetSeconds * TimeSpan.TicksPerSecond;
            if (candidate >= earlier.EffectiveAtUtc.UtcTicks && candidate < end)
                return false;
        }
        return true;
    }

    internal void WriteFingerprintData(BinaryWriter writer)
    {
        writer.Write(Name);
        writer.Write(coveredUntilTicks);
        writer.Write(transitions.Length);
        foreach (var transition in transitions)
        {
            writer.Write(transition.EffectiveAtUtc.UtcTicks);
            writer.Write(transition.OffsetSeconds);
        }
    }

    private int FindSegment(long utcTicks)
    {
        var lower = 0;
        var upper = transitions.Length;
        while (upper - lower > 1)
        {
            var middle = lower + (upper - lower) / 2;
            if (transitions[middle].EffectiveAtUtc.UtcTicks <= utcTicks)
                lower = middle;
            else
                upper = middle;
        }
        return lower;
    }

    private static bool IsUtcSecond(DateTimeOffset instant) =>
        instant.Offset == TimeSpan.Zero && instant.UtcTicks % TimeSpan.TicksPerSecond == 0;
}
