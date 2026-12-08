using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>A page of the report window (docs/overlay.md "The Report Window"), written as its camelCase name.</summary>
[JsonConverter(typeof(ReportPageNameConverter))]
public enum ReportPageName
{
    /// <summary>aUEC per hour by activity, ship, contract faction and difficulty, with the runs behind the figures.</summary>
    Earnings,

    /// <summary>Each ship's running costs by kind, with its hours flown.</summary>
    RunningCosts,

    /// <summary>What losses cost, by ship.</summary>
    Losses,

    /// <summary>The fuel between stops, by ship and route.</summary>
    Fuel,
}

/// <summary>
/// One table of a report page: its title and its rows of cells, laid out as <c>mags report</c> lays them out, each figure
/// already worked out and worded by the background app. The UI cleans every cell before it shows it (GAME-22).
/// </summary>
public sealed record ReportTable(string Title, IReadOnlyList<IReadOnlyList<string>> Rows);

/// <summary>The periods the report window offers: all time, written as <see cref="AllTime"/>, or one month.</summary>
public static class ReportPeriod
{
    /// <summary>All time, the period the window opens at.</summary>
    public const string AllTime = "all";

    /// <summary>
    /// Whether <paramref name="period"/> is written as a period: <see cref="AllTime"/>, or a month as <c>yyyy-MM</c>, so
    /// that the app checks a period the UI asks for before it looks for it (LOCAL-16).
    /// </summary>
    public static bool IsWellFormed(string? period) =>
        period == AllTime
        || (period is { Length: 7 } && DateOnly.TryParseExact(period, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out _));
}

/// <summary>Writes a <see cref="ReportPageName"/> as its camelCase name, and reads no number.</summary>
internal sealed class ReportPageNameConverter() : JsonStringEnumConverter<ReportPageName>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
