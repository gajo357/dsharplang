using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ScheduleCalendarTests
{
    [Fact]
    public void UsesIntrinsicUtcWithoutLoadingRuleData()
    {
        var calendar = Bind("0 9 * * 1", null, null);
        Assert.Equal(new ScheduleCalendarIdentity("UTC", null), calendar.Identity);
        Assert.True(calendar.MatchesInstant(Utc(2026, 1, 5, 9)));
        Assert.False(calendar.MatchesInstant(Utc(2026, 1, 5, 9).AddTicks(1)));
        Assert.False(calendar.MatchesInstant(Utc(2026, 1, 5, 9).ToOffset(TimeSpan.FromHours(1))));
        Assert.False(ScheduleCalendar.TryBind(Parse("* * * * *"), "UTC", null, null, out _));
    }

    [Fact]
    public void RebindsCanonicalAndAliasNamesOnlyToTheSameLoadedArtifact()
    {
        var berlin = Berlin();
        var second = berlin with { Name = "Test/Other" };
        KeyValuePair<string, string>[] aliases =
            [new("Test/BerlinAlias", berlin.Name), new("Test/OtherAlias", second.Name)];
        var snapshot = new ScheduleRuleSnapshot("2026c", [berlin, second], aliases);
        var identical = new ScheduleRuleSnapshot("2026c", [second, berlin], aliases.Reverse());
        var original = Bind("30 2 * * *", "Test/BerlinAlias", snapshot);

        Assert.Equal("Europe/Berlin", original.Identity.CanonicalZone);
        Assert.Equal("2026c", original.Identity.Artifact?.SourceRelease);
        Assert.Equal(snapshot.Artifact, identical.Artifact);
        var schedule = Parse("30 2 * * *");
        Assert.True(ScheduleCalendar.TryBind(schedule, berlin.Name, identical, original.Identity, out var rebound));
        Assert.Equal(original.Identity, rebound.Identity);
        Assert.True(rebound.MatchesInstant(Utc(2026, 10, 25, 0, 30)));
        Assert.False(ScheduleCalendar.TryBind(schedule, "europe/berlin", snapshot, null, out _));
        Assert.False(ScheduleCalendar.TryBind(schedule, berlin.Name, null, original.Identity, out _));
        Assert.False(ScheduleCalendar.TryBind(schedule, second.Name, snapshot, original.Identity, out _));
        Assert.False(ScheduleCalendar.TryBind(schedule, null, snapshot, original.Identity, out _));

        var changed = berlin with
        {
            Transitions = [berlin.Transitions[0], berlin.Transitions[1] with { OffsetSeconds = 3_600 }, berlin.Transitions[2]]
        };
        var changedData = new ScheduleRuleSnapshot("2026c", [changed, second], aliases);
        var changedAliases = new ScheduleRuleSnapshot("2026c", [berlin, second], [aliases[0]]);
        var changedCoverage = new ScheduleRuleSnapshot("2026c",
            [berlin with { CoveredUntilUtc = berlin.CoveredUntilUtc.AddDays(1) }, second], aliases);
        var changedRelease = new ScheduleRuleSnapshot("2026c-rebuild", [berlin, second], aliases);
        foreach (var incompatible in new[] { changedData, changedAliases, changedCoverage, changedRelease })
        {
            Assert.NotEqual(snapshot.Artifact, incompatible.Artifact);
            Assert.False(ScheduleCalendar.TryBind(schedule, berlin.Name, incompatible, original.Identity, out _));
        }
    }

    [Fact]
    public void FreezesRulesAndRefusesEvaluationOutsideSupportedCoverage()
    {
        var berlin = Berlin();
        var transitions = berlin.Transitions.ToArray();
        var snapshot = new ScheduleRuleSnapshot("2026c", [berlin with { Transitions = transitions }], []);
        var calendar = Bind("30 2 * * *", berlin.Name, snapshot);
        transitions[1] = transitions[1] with { OffsetSeconds = 0 };

        Assert.True(calendar.MatchesInstant(Utc(2026, 10, 25, 0, 30)));
        Assert.Throws<ArgumentOutOfRangeException>(() => calendar.MatchesInstant(Utc(2025, 12, 31)));
        Assert.Throws<ArgumentOutOfRangeException>(() => calendar.MatchesInstant(Utc(2026, 1, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => calendar.MatchesInstant(Utc(2026, 12, 31)));
        Assert.Throws<ArgumentOutOfRangeException>(() => calendar.MatchesInstant(Utc(2027, 1, 1)));
    }

    [Fact]
    public void RejectsMalformedZoneCoverageAndAliases()
    {
        var berlin = Berlin();
        Assert.Throws<ArgumentException>(() =>
            new ScheduleRuleSnapshot("2026c", [berlin], [new("Test/Alias", "Unknown")]));
        Assert.Throws<ArgumentException>(() =>
            new ScheduleRuleSnapshot("2026c", [berlin], [new(berlin.Name, berlin.Name)]));
        foreach (var malformed in new[]
        {
            berlin with { Transitions = [] },
            berlin with { Transitions = berlin.Transitions.Reverse().ToArray() },
            berlin with { Transitions = [berlin.Transitions[0], berlin.Transitions[0]] },
            berlin with { Transitions = [berlin.Transitions[0] with { OffsetSeconds = 100_000 }] },
            berlin with { Transitions = [new(Utc(2026, 1, 1).AddTicks(1), 0)] },
            berlin with { CoveredUntilUtc = Utc(2026, 1, 2), Transitions = [berlin.Transitions[0]] }
        })
            Assert.Throws<ArgumentException>(() => new ScheduleRuleSnapshot("2026c", [malformed], []));
    }

    [Fact]
    public void SkipsBerlinGapAndKeepsOnlyTheEarlierMappingOfItsFold()
    {
        var berlin = Berlin();
        var snapshot = new ScheduleRuleSnapshot("2026c", [berlin], []);
        var calendar = Bind("30 2 * * *", berlin.Name, snapshot);
        Assert.Empty(ScanMinutes(calendar, Utc(2026, 3, 29), 180));
        Assert.Equal([Utc(2026, 10, 25, 0, 30)], ScanMinutes(calendar, Utc(2026, 10, 25), 180));
        Assert.Empty(ScanMinutes(calendar, Utc(2026, 10, 25, 1), 60));

        var overlapBoundary = Bind("0 2 * * *", berlin.Name, snapshot);
        Assert.True(overlapBoundary.MatchesInstant(Utc(2026, 10, 25)));
        Assert.False(overlapBoundary.MatchesInstant(Utc(2026, 10, 25, 1)));
        var afterOverlap = Bind("0 3 * * *", berlin.Name, snapshot);
        Assert.True(afterOverlap.MatchesInstant(Utc(2026, 10, 25, 2)));
    }

    [Fact]
    public void SuppressesTheLaterMappingOfANonHourFold()
    {
        var zone = new ScheduleZoneData("Test/HalfHourFold", Utc(2027, 1, 1),
            [new(Utc(2026, 1, 1), 7_200), new(Utc(2026, 10, 25, 1), 5_400)]);
        var snapshot = new ScheduleRuleSnapshot("test", [zone], []);
        var calendar = Bind("45 2 * * *", zone.Name, snapshot);
        Assert.Equal([Utc(2026, 10, 25, 0, 45)], ScanMinutes(calendar, Utc(2026, 10, 25), 120));
        Assert.False(calendar.MatchesInstant(Utc(2026, 10, 25, 1, 15)));
    }

    [Fact]
    public void ComparesCivilMinutesAtFullHistoricalOffsetPrecision()
    {
        var zone = new ScheduleZoneData("Test/SecondPrecision", Utc(1901, 1, 1),
            [new(Utc(1900, 1, 1), 19 * 60 + 32)]);
        var snapshot = new ScheduleRuleSnapshot("test", [zone], []);
        var calendar = Bind("0 12 * * *", zone.Name, snapshot);
        var instant = Utc(1900, 5, 1, 11, 40).AddSeconds(28);
        Assert.True(calendar.MatchesInstant(instant));
        Assert.False(calendar.MatchesInstant(instant.AddTicks(1)));
        Assert.False(calendar.MatchesInstant(Utc(1900, 5, 1, 11, 40)));
    }

    // Projected from the pinned 2026c TZif rules recorded in the issue plan.
    private static ScheduleZoneData Berlin() => new("Europe/Berlin", Utc(2027, 1, 1),
        [new(Utc(2026, 1, 1), 3_600), new(Utc(2026, 3, 29, 1), 7_200), new(Utc(2026, 10, 25, 1), 3_600)]);

    private static DateTimeOffset[] ScanMinutes(ScheduleCalendar calendar, DateTimeOffset start, int count) =>
        Enumerable.Range(0, count).Select(minute => start.AddMinutes(minute)).Where(calendar.MatchesInstant).ToArray();

    private static ScheduleCalendar Bind(string expression, string? zone, ScheduleRuleSnapshot? snapshot)
    {
        Assert.True(ScheduleCalendar.TryBind(Parse(expression), zone, snapshot, null, out var calendar));
        return Assert.IsType<ScheduleCalendar>(calendar);
    }

    private static NumericCronSchedule Parse(string expression)
    {
        Assert.True(NumericCronSchedule.TryParse(expression, out var schedule));
        return Assert.IsType<NumericCronSchedule>(schedule);
    }

    private static DateTimeOffset Utc(int year, int month, int day, int hour = 0, int minute = 0) =>
        new(year, month, day, hour, minute, 0, TimeSpan.Zero);
}
