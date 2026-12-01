using Quartermaster.Calendar;

namespace Quartermaster.Tests.Calendar;

public sealed class LocalCalendarTests
{
    private static readonly TimeZoneInfo Ahead = TimeZoneInfo.CreateCustomTimeZone("Made-Up +2", TimeSpan.FromHours(2), "Made-Up +2", "Made-Up +2");

    [Fact]
    public void LocalDateAndMonthOf_AreInTheLocalTime()
    {
        var lastOfOctoberUtc = new DateTimeOffset(2026, 10, 31, 23, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateOnly(2026, 11, 1), LocalCalendar.LocalDate(lastOfOctoberUtc, Ahead));
        Assert.Equal("2026-11", LocalCalendar.MonthOf(lastOfOctoberUtc, Ahead));
        Assert.Equal("2026-10", LocalCalendar.MonthOf(lastOfOctoberUtc, TimeZoneInfo.Utc));
    }

    [Theory]
    [InlineData("all", true)]
    [InlineData("2026-11", true)]
    [InlineData("2026-11-01", true)]
    [InlineData("2026-10", false)]
    [InlineData("2026-11-02", false)]
    public void InPeriod_TakesAllAMonthOrADay(string period, bool inIt) =>
        Assert.Equal(inIt, LocalCalendar.InPeriod(new DateOnly(2026, 11, 1), period));

    [Fact]
    public void Days_CutsASpanAtTheLocalMidnights()
    {
        // 21:00 on the 31st to 01:30 on the 2nd, local.
        var from = new DateTimeOffset(2026, 10, 31, 19, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 11, 1, 23, 30, 0, TimeSpan.Zero);

        Assert.Equal(
            [(new DateOnly(2026, 10, 31), 3.0), (new DateOnly(2026, 11, 1), 24.0), (new DateOnly(2026, 11, 2), 1.5)],
            LocalCalendar.Days(from, to, Ahead));
    }
}
