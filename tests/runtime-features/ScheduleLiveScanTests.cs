using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class ScheduleLiveScanTests
{
    [Fact]
    public void LiveMinutesAfterRecoveryAreTheSameForEveryMissedPolicy()
    {
        var calendar = Calendar("* * * * *");
        var progress = Utc(1, 5, 10);
        var recoveryCutoff = progress.AddMinutes(3);
        var liveCutoff = progress.AddMinutes(5);
        var cases = new (ScheduleRecoveryPolicy Policy, DateTimeOffset[] Missed, long Discarded)[]
        {
            (ScheduleRecoveryPolicy.Skip, [], 3),
            (ScheduleRecoveryPolicy.RunOnce, [recoveryCutoff], 2),
            (ScheduleRecoveryPolicy.CatchUp(2, TimeSpan.FromMinutes(1)), [progress.AddMinutes(2), recoveryCutoff], 1)
        };
        foreach (var (policy, missed, discarded) in cases)
        {
            var recovery = new ScheduleRecoveryScan(calendar, policy, progress, recoveryCutoff);
            var recovered = Assert.IsType<ScheduleRecoverySelection>(recovery.Advance(16));
            Assert.Equal(missed, recovered.Occurrences);
            Assert.Equal(discarded, recovered.DiscardedCount);

            var live = Finish(new ScheduleLiveScan(calendar, recovered.Progress, liveCutoff, 3), 1);
            Assert.Equal(recoveryCutoff, live.OriginalProgress);
            Assert.Equal(liveCutoff, live.Progress);
            Assert.Equal([progress.AddMinutes(4), liveCutoff], live.Occurrences);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(64)]
    public void FullBatchesAdvanceToTheLastMatchAndTheFinalBatchDrainsTheCutoff(int budget)
    {
        var calendar = Calendar("* * * * *");
        var start = Utc(1, 5, 10, 3);
        var cutoff = start.AddMinutes(5).AddTicks(1);

        var first = Finish(new ScheduleLiveScan(calendar, start, cutoff, 2), budget);
        Assert.Equal(start, first.OriginalProgress);
        Assert.Equal(start.AddMinutes(2), first.Progress);
        Assert.Equal([start.AddMinutes(1), start.AddMinutes(2)], first.Occurrences);

        var second = Finish(new ScheduleLiveScan(calendar, first.Progress, cutoff, 2), budget);
        Assert.Equal(first.Progress, second.OriginalProgress);
        Assert.Equal(start.AddMinutes(4), second.Progress);
        Assert.Equal([start.AddMinutes(3), start.AddMinutes(4)], second.Occurrences);

        var final = Finish(new ScheduleLiveScan(calendar, second.Progress, cutoff, 2), budget);
        Assert.Equal(second.Progress, final.OriginalProgress);
        Assert.Equal(cutoff, final.Progress);
        Assert.Equal([start.AddMinutes(5)], final.Occurrences);

        var drained = Finish(new ScheduleLiveScan(calendar, final.Progress, cutoff, 2), budget);
        Assert.Equal(cutoff, drained.Progress);
        Assert.Empty(drained.Occurrences);
    }

    [Fact]
    public void EmptyIntervalsChargeSparseCandidatesAndAdvanceThroughTheCutoff()
    {
        var calendar = Calendar("0 0 30 2 *");
        var start = Utc(1, 5, 10).AddSeconds(1);
        var cutoff = Utc(1, 5, 10, 3);
        var scan = new ScheduleLiveScan(calendar, start, cutoff, 2);

        Assert.Null(scan.Advance(1)); // Enter the segment.
        Assert.Null(scan.Advance(1));
        Assert.Null(scan.Advance(1));
        var selection = Assert.IsType<ScheduleLiveSelection>(scan.Advance(1));
        Assert.Equal(cutoff, selection.Progress);
        Assert.Empty(selection.Occurrences);
        Assert.Throws<InvalidOperationException>(() => scan.Advance(1));
    }

    [Fact]
    public void ClockRollbackKeepsProgressUntilAValidLaterCutoff()
    {
        var calendar = Calendar("* * * * *");
        var progress = Utc(1, 5, 10, 5);
        var rollback = Finish(new ScheduleLiveScan(calendar, progress, progress.AddMinutes(-1), 1), 1);
        Assert.Equal(progress, rollback.Progress);
        Assert.Empty(rollback.Occurrences);

        var resumed = Finish(new ScheduleLiveScan(calendar, rollback.Progress, progress.AddMinutes(1), 1), 1);
        Assert.Equal(progress.AddMinutes(1), resumed.Progress);
        Assert.Equal([resumed.Progress], resumed.Occurrences);
    }

    [Fact]
    public void PinnedRulesSkipTheGapAndTheSecondMappingOfAFold()
    {
        var zone = new ScheduleZoneData("Europe/Berlin", Utc(12, 31).AddDays(1),
            [new(Utc(1, 1), 3_600), new(Utc(3, 29, 1), 7_200), new(Utc(10, 25, 1), 3_600)]);
        var calendar = Calendar("30 2 * * *", zone, "2026c");
        var springCutoff = Utc(3, 29, 3);
        var spring = Finish(new ScheduleLiveScan(calendar, Utc(3, 29), springCutoff, 2), 1);
        Assert.Equal(springCutoff, spring.Progress);
        Assert.Empty(spring.Occurrences);

        var fallCutoff = Utc(10, 25, 3);
        var first = Finish(new ScheduleLiveScan(calendar, Utc(10, 25), fallCutoff, 1), 1);
        Assert.Equal(Utc(10, 25, 0, 30), first.Progress);
        Assert.Equal([first.Progress], first.Occurrences);
        var remainder = Finish(new ScheduleLiveScan(calendar, first.Progress, fallCutoff, 1), 1);
        Assert.Equal(fallCutoff, remainder.Progress);
        Assert.Empty(remainder.Occurrences);
    }

    [Fact]
    public void ShortSegmentsConsumeBudgetAndExactSecondPrecisionMatchesAreIncluded()
    {
        var start = Utc(1, 5, 10);
        var transition = start.AddSeconds(30);
        var zone = new ScheduleZoneData("Test/Seconds", Utc(2, 1),
            [new(Utc(1, 1), 0), new(start.AddSeconds(15), 0), new(transition, 30)]);
        var calendar = Calendar("* * * * *", zone);
        var scan = new ScheduleLiveScan(calendar, start, transition, 1);
        Assert.Null(scan.Advance(1));
        Assert.Null(scan.Advance(1));
        Assert.Null(scan.Advance(1));
        var selection = Assert.IsType<ScheduleLiveSelection>(scan.Advance(1));
        Assert.Equal(transition, selection.Progress);
        Assert.Equal([transition], selection.Occurrences);
    }

    [Fact]
    public void CancellationAbandonsAnUnfinishedPrefixAndAllowsRecomputation()
    {
        var calendar = Calendar("* * * * *");
        var progress = Utc(1, 5, 10);
        var cutoff = progress.AddMinutes(3);
        var scan = new ScheduleLiveScan(calendar, progress, cutoff, 2);
        Assert.Null(scan.Advance(2)); // Enter the segment and retain the first match.

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => scan.Advance(8, cancellation.Token));
        Assert.Throws<InvalidOperationException>(() => scan.Advance(8));

        var restarted = Finish(new ScheduleLiveScan(calendar, progress, cutoff, 2), 8);
        Assert.Equal(progress.AddMinutes(2), restarted.Progress);
        Assert.Equal([progress.AddMinutes(1), restarted.Progress], restarted.Occurrences);
    }

    [Fact]
    public void InvalidBoundsAndCoverageAreRejectedBeforeReturningAnyPrefix()
    {
        var zone = new ScheduleZoneData("Test/Finite", Utc(2, 1), [new(Utc(1, 1), 0)]);
        var calendar = Calendar("* * * * *", zone);
        var progress = Utc(1, 5, 10);
        var cutoff = progress.AddMinutes(1);
        var nonUtc = progress.ToOffset(TimeSpan.FromHours(1));
        Assert.Throws<ArgumentException>(() => new ScheduleLiveScan(calendar, nonUtc, cutoff, 1));
        Assert.Throws<ArgumentException>(() => new ScheduleLiveScan(calendar, progress, nonUtc, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScheduleLiveScan(calendar, progress, cutoff, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScheduleLiveScan(calendar, progress, Utc(2, 1), 1));

        var scan = new ScheduleLiveScan(calendar, progress, cutoff, 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => scan.Advance(0));
        Assert.Equal([cutoff], Finish(scan, 8).Occurrences);
    }

    private static ScheduleLiveSelection Finish(ScheduleLiveScan scan, int budget)
    {
        for (var step = 0; step < 1024; step++)
        {
            if (scan.Advance(budget) is { } selection)
                return selection;
        }
        throw new InvalidOperationException("The test scan did not finish within its expected bounds.");
    }

    private static ScheduleCalendar Calendar(string expression, ScheduleZoneData? zone = null, string release = "test")
    {
        Assert.True(NumericCronSchedule.TryParse(expression, out var cron));
        var snapshot = zone is null ? null : new ScheduleRuleSnapshot(release, [zone], []);
        Assert.True(ScheduleCalendar.TryBind(cron, zone?.Name, snapshot, null, out var calendar));
        return Assert.IsType<ScheduleCalendar>(calendar);
    }

    private static DateTimeOffset Utc(int month, int day, int hour = 0, int minute = 0) =>
        new(2026, month, day, hour, minute, 0, TimeSpan.Zero);
}
