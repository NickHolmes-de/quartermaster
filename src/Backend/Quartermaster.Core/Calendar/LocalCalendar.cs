using System.Globalization;

namespace Quartermaster.Calendar;

/// <summary>
/// The calendar of the PC's local time, worked out in one place, so that the ledger's periods, its queries and the LLM's
/// prompt agree on which day and month a moment falls in (docs/ledger-measures.md "aUEC per Hour"). A period is named as the
/// ledger's measures name it: <see cref="AllTime"/>, a month as <c>yyyy-MM</c>, or a day as <c>yyyy-MM-dd</c>.
/// </summary>
public static class LocalCalendar
{
    /// <summary>The period of every moment.</summary>
    public const string AllTime = "all";

    /// <summary>The date <paramref name="time"/> falls on in <paramref name="local"/> time.</summary>
    public static DateOnly LocalDate(DateTimeOffset time, TimeZoneInfo local) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time, local).DateTime);

    /// <summary>The month <paramref name="time"/> falls in, in <paramref name="local"/> time, as <c>yyyy-MM</c>.</summary>
    public static string MonthOf(DateTimeOffset time, TimeZoneInfo local) => MonthOf(LocalDate(time, local));

    /// <summary>The month of <paramref name="date"/>, as <c>yyyy-MM</c>.</summary>
    public static string MonthOf(DateOnly date) => date.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    /// <summary><paramref name="date"/> as <c>yyyy-MM-dd</c>, the name of its day as a period.</summary>
    public static string DayOf(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Whether <paramref name="date"/> falls in <paramref name="period"/>: all, its month, or its day.</summary>
    public static bool InPeriod(DateOnly date, string period) =>
        period == AllTime || period == MonthOf(date) || period == DayOf(date);

    /// <summary>Whether <paramref name="time"/> falls in <paramref name="period"/>, in <paramref name="local"/> time.</summary>
    public static bool InPeriod(DateTimeOffset time, TimeZoneInfo local, string period) =>
        period == AllTime || InPeriod(LocalDate(time, local), period);

    /// <summary>
    /// The span from <paramref name="from"/> to <paramref name="to"/> cut at the local midnights, with the hours on each
    /// day, so that time flown across midnight or a month's end counts in each.
    /// </summary>
    public static IEnumerable<(DateOnly Day, double Hours)> Days(DateTimeOffset from, DateTimeOffset to, TimeZoneInfo local)
    {
        ArgumentNullException.ThrowIfNull(local);
        var at = from;
        while (at < to)
        {
            var day = LocalDate(at, local);
            var midnight = day.AddDays(1).ToDateTime(TimeOnly.MinValue);
            var end = new DateTimeOffset(midnight, local.GetUtcOffset(midnight));

            // A zone whose clocks change at midnight can name a midnight that is not after the moment; step an hour on.
            end = end > at ? end : at.AddHours(1);
            var stop = end < to ? end : to;
            yield return (day, (stop - at).TotalHours);
            at = stop;
        }
    }
}
