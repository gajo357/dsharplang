using System.Diagnostics.CodeAnalysis;

namespace DSharp.Runtime;

internal sealed class NumericCronSchedule
{
    private readonly ulong minutes;
    private readonly ulong hours;
    private readonly ulong daysOfMonth;
    private readonly ulong months;
    private readonly ulong daysOfWeek;

    private NumericCronSchedule(ulong minutes, ulong hours, ulong daysOfMonth, ulong months, ulong daysOfWeek)
    {
        this.minutes = minutes;
        this.hours = hours;
        this.daysOfMonth = daysOfMonth;
        this.months = months;
        this.daysOfWeek = daysOfWeek;
    }

    internal static bool TryParse(string? expression, [NotNullWhen(true)] out NumericCronSchedule? schedule)
    {
        schedule = null;
        var input = expression.AsSpan();
        // Reserve one extra slot so a sixth field cannot satisfy the grammar.
        Span<Range> fields = stackalloc Range[6];
        if (input.SplitAny(fields, " \t", StringSplitOptions.RemoveEmptyEntries) != 5)
            return false;

        var dayOfMonth = input[fields[2]];
        var dayOfWeek = input[fields[4]];
        if (!dayOfMonth.SequenceEqual("*") && !dayOfWeek.SequenceEqual("*"))
            return false;
        if (!TryReadField(input[fields[0]], 0, 59, out var minutes) ||
            !TryReadField(input[fields[1]], 0, 23, out var hours) ||
            !TryReadField(dayOfMonth, 1, 31, out var daysOfMonth) ||
            !TryReadField(input[fields[3]], 1, 12, out var months) ||
            !TryReadField(dayOfWeek, 0, 6, out var daysOfWeek))
            return false;

        schedule = new NumericCronSchedule(minutes, hours, daysOfMonth, months, daysOfWeek);
        return true;
    }

    internal bool MatchesUtcMinute(DateTimeOffset instant) =>
        instant.Offset == TimeSpan.Zero && MatchesCivilMinute(instant.UtcDateTime);

    internal bool MatchesCivilMinute(DateTime civilTime) =>
        civilTime.Ticks % TimeSpan.TicksPerMinute == 0 &&
        Contains(minutes, civilTime.Minute) && Contains(hours, civilTime.Hour) &&
        Contains(daysOfMonth, civilTime.Day) && Contains(months, civilTime.Month) &&
        Contains(daysOfWeek, (int)civilTime.DayOfWeek);

    private static bool TryReadField(ReadOnlySpan<char> field, int minimum, int maximum, out ulong mask)
    {
        mask = 0;
        foreach (var item in field.Split(','))
        {
            if (!TryReadItem(field[item], minimum, maximum, out var first, out var last, out var step))
                return false;
            // A step larger than the interval selects only its first value.
            step = Math.Min(step, last - first + 1);
            for (var value = first; value <= last; value += step)
                mask |= 1UL << value;
        }
        return true;
    }

    private static bool TryReadItem(ReadOnlySpan<char> item, int minimum, int maximum,
        out int first, out int last, out int step)
    {
        first = minimum;
        last = maximum;
        step = 1;
        var slash = item.IndexOf('/');
        var values = slash < 0 ? item : item[..slash];
        if (slash >= 0 && (!TryReadNumber(item[(slash + 1)..], out step) || step == 0))
            return false;

        if (values.SequenceEqual("*"))
            return true;

        var dash = values.IndexOf('-');
        if (dash < 0)
        {
            if (slash >= 0 || !TryReadNumber(values, out first))
                return false;
            last = first;
        }
        else if (!TryReadNumber(values[..dash], out first) ||
            !TryReadNumber(values[(dash + 1)..], out last))
        {
            return false;
        }

        return first >= minimum && last <= maximum && first <= last;
    }

    private static bool TryReadNumber(ReadOnlySpan<char> digits, out int value)
    {
        value = 0;
        foreach (var digit in digits)
        {
            if (!char.IsAsciiDigit(digit) || value > (int.MaxValue - (digit - '0')) / 10)
                return false;
            value = value * 10 + (digit - '0');
        }
        return !digits.IsEmpty;
    }

    private static bool Contains(ulong mask, int value) => (mask & (1UL << value)) != 0;
}
