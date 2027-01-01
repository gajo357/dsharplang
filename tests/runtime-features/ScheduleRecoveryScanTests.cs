using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ScheduleRecoveryScanTests
{
    [Fact]
    public void SelectsFromExactUtcIntervalWithInclusiveAgeAndCountLimits()
    {
        var calendar = Calendar("* * * * *");
        var progress = Utc(1, 5, 10).AddSeconds(30);
        var cutoff = Utc(1, 5, 10, 5);
        var cases = new (ScheduleRecoveryPolicy Policy, int FirstMinute, int Count)[]
        {
            (ScheduleRecoveryPolicy.Skip, 0, 0),
            (ScheduleRecoveryPolicy.RunOnce, 5, 1),
            (ScheduleRecoveryPolicy.CatchUp(2, TimeSpan.FromMinutes(3)), 4, 2),
            (ScheduleRecoveryPolicy.CatchUp(5, TimeSpan.FromMinutes(3)), 2, 4),
            (ScheduleRecoveryPolicy.CatchUp(5, TimeSpan.FromSeconds(30)), 5, 1)
        };
        foreach (var (policy, firstMinute, count) in cases)
        {
            var result = Finish(new ScheduleRecoveryScan(calendar, policy, progress, cutoff), 2);
            Assert.Equal(progress, result.OriginalProgress);
            Assert.Equal(cutoff, result.Progress);
            Assert.Equal(Enumerable.Range(firstMinute, count).Select(minute => Utc(1, 5, 10, minute)), result.Occurrences);
            Assert.Equal(5 - count, result.DiscardedCount);
        }
    }

    [Fact]
    public void PreservesProgressOnClockReversalAndExcludesTheActivationInstant()
    {
        var calendar = Calendar("* * * * *");
        var progress = Utc(1, 5, 10);
        foreach (var cutoff in new[] { progress.AddHours(-1), progress })
        {
            var result = Finish(new ScheduleRecoveryScan(calendar, ScheduleRecoveryPolicy.RunOnce, progress, cutoff), 1);
            Assert.Equal(progress, result.Progress);
            Assert.Empty(result.Occurrences);
            Assert.Equal(0, result.DiscardedCount);
        }

        var resumed = Finish(new ScheduleRecoveryScan(calendar, ScheduleRecoveryPolicy.RunOnce,
            progress, progress.AddMinutes(1)), 1);
        Assert.Equal([progress.AddMinutes(1)], resumed.Occurrences);
        Assert.Equal(0, resumed.DiscardedCount);
        var maximum = Finish(new ScheduleRecoveryScan(calendar, ScheduleRecoveryPolicy.Skip,
            DateTimeOffset.MaxValue.AddMinutes(-1), DateTimeOffset.MaxValue), 1);
        Assert.Equal(DateTimeOffset.MaxValue, maximum.Progress);
        Assert.Equal(1, maximum.DiscardedCount);
    }

    [Fact]
    public void SparseCandidatesConsumeBudgetEvenWithNoMatches()
    {
        var start = Utc(1, 5, 10);
        var cutoff = start.AddMinutes(3);
        var scan = new ScheduleRecoveryScan(Calendar("0 0 30 2 *"), ScheduleRecoveryPolicy.Skip, start, cutoff);
        Assert.Null(scan.Advance(1)); // Enter the UTC segment.
        Assert.Null(scan.Advance(1));
        Assert.Null(scan.Advance(1));
        var result = Assert.IsType<ScheduleRecoverySelection>(scan.Advance(1));
        Assert.Equal(cutoff, result.Progress);
        Assert.Empty(result.Occurrences);
        Assert.Equal(0, result.DiscardedCount);
    }

    [Fact]
    public void AvoidsRetainingOrRecountingTheSecondMappingOfABerlinFold()
    {
        var calendar = Berlin("30 2 * * *");
        var policy = ScheduleRecoveryPolicy.CatchUp(4, TimeSpan.FromHours(8));
        var spring = Finish(new ScheduleRecoveryScan(calendar, policy, Utc(3, 29), Utc(3, 29, 3)), 1);
        Assert.Empty(spring.Occurrences);
        Assert.Equal(0, spring.DiscardedCount);

        var cutoff = Utc(10, 25, 3);
        var small = Finish(new ScheduleRecoveryScan(calendar, policy, Utc(10, 25), cutoff), 1);
        var large = Finish(new ScheduleRecoveryScan(calendar, policy, Utc(10, 25), cutoff), 512);
        Assert.Equal([Utc(10, 25, 0, 30)], small.Occurrences);
        Assert.Equal(small.Occurrences.ToArray(), large.Occurrences.ToArray());
        Assert.Equal(small.Progress, large.Progress);
        Assert.Equal(0, small.DiscardedCount);
        Assert.Equal(small.DiscardedCount, large.DiscardedCount);

        var insideFold = Finish(new ScheduleRecoveryScan(calendar, policy, Utc(10, 25, 1), cutoff), 3);
        Assert.Empty(insideFold.Occurrences);
        Assert.Equal(0, insideFold.DiscardedCount);
    }

    [Fact]
    public void ChargesEverySegmentAndIncludesAnOccurrenceAtTheTransitionTick()
    {
        var zone = new ScheduleZoneData("Test/ShortSegments", Utc(2, 1),
            [new(Utc(1, 1), 0), new(Utc(1, 5, 10).AddSeconds(15), 0), new(Utc(1, 5, 10, 1), 60)]);
        var calendar = Calendar("* * * * *", zone);
        var scan = new ScheduleRecoveryScan(calendar, ScheduleRecoveryPolicy.RunOnce, Utc(1, 5, 10), Utc(1, 5, 10, 1));
        Assert.Null(scan.Advance(1));
        Assert.Null(scan.Advance(1));
        Assert.Null(scan.Advance(1));
        var result = Assert.IsType<ScheduleRecoverySelection>(scan.Advance(1));
        Assert.Equal([Utc(1, 5, 10, 1)], result.Occurrences);
        Assert.Equal(0, result.DiscardedCount);
    }

    [Fact]
    public void MatchesWholeWallMinutesAtSecondPrecision()
    {
        var zone = new ScheduleZoneData("Test/Seconds", Utc(2, 1), [new(Utc(1, 1), 19 * 60 + 32)]);
        var calendar = Calendar("* * * * *", zone);
        var first = Utc(1, 5, 10).AddSeconds(28);
        var cutoff = first.AddMinutes(1);
        var result = Finish(new ScheduleRecoveryScan(calendar, ScheduleRecoveryPolicy.RunOnce, first, cutoff), 1);
        Assert.Equal([cutoff], result.Occurrences);
        Assert.Equal(0, result.DiscardedCount);
    }

    [Fact]
    public void RejectsAnUncoveredIntervalBeforeScanning()
    {
        var calendar = Berlin("* * * * *");
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ScheduleRecoveryScan(calendar, ScheduleRecoveryPolicy.Skip, Utc(1, 1), Utc(1, 10)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ScheduleRecoveryScan(calendar, ScheduleRecoveryPolicy.Skip, Utc(12, 27), Utc(12, 31)));
    }

    [Fact]
    public void CancellationAbandonsRetainedMatchesAndRestartRecomputesFromProgress()
    {
        var calendar = Calendar("* * * * *");
        var policy = ScheduleRecoveryPolicy.RunOnce;
        var progress = Utc(1, 5, 10);
        var cutoff = progress.AddMinutes(3);
        var scan = new ScheduleRecoveryScan(calendar, policy, progress, cutoff);
        Assert.Null(scan.Advance(2));
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => scan.Advance(8, cancel.Token));
        Assert.Throws<InvalidOperationException>(() => scan.Advance(8));

        var restarted = Finish(new ScheduleRecoveryScan(calendar, policy, progress, cutoff), 8);
        Assert.Equal([cutoff], restarted.Occurrences);
        Assert.Equal(2, restarted.DiscardedCount);
    }

    [Fact]
    public void RejectsInvalidBoundsAndStepBudget()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ScheduleRecoveryPolicy.CatchUp(0, TimeSpan.FromMinutes(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ScheduleRecoveryPolicy.CatchUp(1, TimeSpan.Zero));
        var calendar = Calendar("* * * * *");
        var utc = Utc(1, 5, 10);
        var nonUtc = utc.ToOffset(TimeSpan.FromHours(1));
        Assert.Throws<ArgumentException>(() => new ScheduleRecoveryScan(calendar, ScheduleRecoveryPolicy.Skip, nonUtc, utc));
        Assert.Throws<ArgumentException>(() => new ScheduleRecoveryScan(calendar, ScheduleRecoveryPolicy.Skip, utc, nonUtc));
        var scan = new ScheduleRecoveryScan(calendar, ScheduleRecoveryPolicy.Skip, utc, utc.AddMinutes(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => scan.Advance(0));
    }

    private static ScheduleCalendar Berlin(string expression) => Calendar(expression,
        new ScheduleZoneData("Europe/Berlin", Utc(12, 31).AddDays(1),
            [new(Utc(1, 1), 3_600), new(Utc(3, 29, 1), 7_200), new(Utc(10, 25, 1), 3_600)]),
        "2026c");

    private static ScheduleCalendar Calendar(string expression, ScheduleZoneData? zone = null, string release = "test")
    {
        Assert.True(NumericCronSchedule.TryParse(expression, out var cron));
        var snapshot = zone is null ? null : new ScheduleRuleSnapshot(release, [zone], []);
        Assert.True(ScheduleCalendar.TryBind(cron, zone?.Name, snapshot, null, out var calendar));
        return Assert.IsType<ScheduleCalendar>(calendar);
    }

    private static ScheduleRecoverySelection Finish(ScheduleRecoveryScan scan, int budget)
    {
        for (var step = 0; step < 1024; step++)
        {
            if (scan.Advance(budget) is { } selection)
                return selection;
        }
        throw new InvalidOperationException("The test scan did not finish within its expected bounds.");
    }

    private static DateTimeOffset Utc(int month, int day, int hour = 0, int minute = 0) =>
        new(2026, month, day, hour, minute, 0, TimeSpan.Zero);
}
