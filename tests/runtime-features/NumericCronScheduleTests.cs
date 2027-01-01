using DSharp.Runtime;
using Xunit;

namespace DSharp.Runtime.Tests.Features;

public sealed class NumericCronScheduleTests
{
    [Fact]
    public void MatchesBothDayFieldFormsAtTheirNumericBounds()
    {
        var monthEnd = Parse(" \t059\t023 031\t012 *\t ");
        Assert.True(monthEnd.MatchesUtcMinute(Utc(2026, 12, 31, 23, 59)));
        Assert.False(monthEnd.MatchesUtcMinute(Utc(2026, 12, 30, 23, 59)));
        Assert.False(monthEnd.MatchesUtcMinute(Utc(2027, 1, 31, 23, 59)));
        Assert.False(monthEnd.MatchesUtcMinute(Utc(2026, 12, 31, 22, 59)));
        Assert.False(monthEnd.MatchesUtcMinute(Utc(2026, 12, 31, 23, 58)));

        var firstDay = Parse("0 0 1 1 *");
        Assert.True(firstDay.MatchesUtcMinute(Utc(2026, 1, 1)));
        Assert.False(firstDay.MatchesUtcMinute(Utc(2026, 1, 2)));
        var weekend = Parse("0 0 * 1 0,6");
        Assert.True(weekend.MatchesUtcMinute(Utc(2026, 1, 3)));
        Assert.True(weekend.MatchesUtcMinute(Utc(2026, 1, 4)));
        Assert.False(weekend.MatchesUtcMinute(Utc(2026, 1, 5)));
        Assert.True(Parse("0 9 * * 1").MatchesUtcMinute(Utc(2026, 1, 5, 9)));
    }

    [Theory]
    [InlineData("15-45/15,15,2 0 * * *", "2,15,30,45")]
    [InlineData("*/20,5-10/3 0 * * *", "0,5,8,20,40")]
    [InlineData("4-5/2147483647,6-6 0 * * *", "4,6")]
    [InlineData("0000000000000000000000002 0 * * *", "2")]
    public void ExpandsListsAndAnchorsEachStepToItsItem(string expression, string expectedMinutes)
    {
        var schedule = Parse(expression);
        var matches = Enumerable.Range(0, 60)
            .Where(minute => schedule.MatchesUtcMinute(Utc(2026, 1, 5, 0, minute)));
        Assert.Equal(expectedMinutes, string.Join(",", matches));
    }

    [Fact]
    public void UsesTheFieldMinimumForWildcardSteps()
    {
        var schedule = Parse("0 0 */2 */2 *");
        Assert.True(schedule.MatchesUtcMinute(Utc(2026, 1, 1)));
        Assert.True(schedule.MatchesUtcMinute(Utc(2026, 3, 3)));
        Assert.False(schedule.MatchesUtcMinute(Utc(2026, 1, 2)));
        Assert.False(schedule.MatchesUtcMinute(Utc(2026, 2, 1)));
    }

    [Fact]
    public void MatchesExistingGregorianDatesAtWholeUtcMinutes()
    {
        var leapDay = Parse("0 0 29 2 *");
        Assert.True(leapDay.MatchesUtcMinute(Utc(2028, 2, 29)));
        Assert.True(leapDay.MatchesUtcMinute(Utc(2000, 2, 29)));
        Assert.False(leapDay.MatchesUtcMinute(Utc(2100, 2, 28)));

        var impossibleDate = Parse("0 0 30 2 *");
        Assert.All(Enumerable.Range(1, 29), day =>
            Assert.False(impossibleDate.MatchesUtcMinute(Utc(2028, 2, day))));

        var everyMinute = Parse("* * * * *");
        var instant = Utc(2026, 1, 5);
        Assert.True(everyMinute.MatchesUtcMinute(instant));
        Assert.False(everyMinute.MatchesUtcMinute(instant.AddSeconds(1)));
        Assert.False(everyMinute.MatchesUtcMinute(instant.AddTicks(1)));
        Assert.False(everyMinute.MatchesUtcMinute(instant.ToOffset(TimeSpan.FromHours(1))));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t ")]
    [InlineData("0 0 * *")]
    [InlineData("0 0 * * * 2026")]
    [InlineData("@daily")]
    [InlineData("0 0 * * SUN")]
    [InlineData("0 0 L * *")]
    [InlineData("0 0 * * 1#1")]
    [InlineData("0 0 1W * *")]
    [InlineData("0 0 ? * *")]
    [InlineData("* * * * *\n")]
    [InlineData("0\u00a00 * * *")]
    [InlineData("٠ 0 * * *")]
    [InlineData("+1 0 * * *")]
    [InlineData("1\0 0 * * *")]
    [InlineData("60 0 * * *")]
    [InlineData("0 24 * * *")]
    [InlineData("0 0 0 * *")]
    [InlineData("0 0 32 * *")]
    [InlineData("0 0 * 0 *")]
    [InlineData("0 0 * 13 *")]
    [InlineData("0 0 * * 7")]
    [InlineData("0 0 1 * 1")]
    [InlineData("0 9 */1 * 1")]
    [InlineData("0 9 1 * *,0")]
    [InlineData("0 9 1-31 * */1")]
    [InlineData("2, 0 * * *")]
    [InlineData("2,,3 0 * * *")]
    [InlineData(",2 0 * * *")]
    [InlineData("3-2 0 * * *")]
    [InlineData("2- 0 * * *")]
    [InlineData("59-60 0 * * *")]
    [InlineData("0 0 * * 6-0")]
    [InlineData("5/2 0 * * *")]
    [InlineData("*/0 0 * * *")]
    [InlineData("*/ 0 * * *")]
    [InlineData("*/-1 0 * * *")]
    [InlineData("1-2/1/1 0 * * *")]
    [InlineData("1--2 0 * * *")]
    [InlineData("2147483648 0 * * *")]
    [InlineData("*/2147483648 0 * * *")]
    public void RejectsMalformedExpressions(string? expression)
    {
        Assert.False(NumericCronSchedule.TryParse(expression, out var schedule));
        Assert.Null(schedule);
    }

    private static NumericCronSchedule Parse(string expression)
    {
        Assert.True(NumericCronSchedule.TryParse(expression, out var schedule));
        return Assert.IsType<NumericCronSchedule>(schedule);
    }

    private static DateTimeOffset Utc(int year, int month, int day, int hour = 0, int minute = 0) =>
        new(year, month, day, hour, minute, 0, TimeSpan.Zero);
}
