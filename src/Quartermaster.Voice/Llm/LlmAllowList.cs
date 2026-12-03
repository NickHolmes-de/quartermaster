using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Quartermaster.Voice.Llm;

/// <summary>
/// The allow-list (DATA-13, docs/voice.md "The Allow-List"): the records every tool result sent to the LLM is built
/// from, in one place. <see cref="LlmJson"/>, the source-generated context that writes them, knows only these records,
/// so that a field not in them has no way into a request. Every figure is a string, rounded as it is to be spoken
/// (<see cref="Figures"/>), and every name from the game is a <see cref="GameName"/>, cleaned and cut at 64 characters.
/// Each cap on a result's rows is a constant here, applied only in <see cref="Bounded"/>, through each record's
/// <see cref="IToolResult{TSelf}.Capped"/>, so that a query returns every row and the allow-list cuts and counts them.
/// A field is added only by a commit that adds it here and to the table in <c>docs/voice.md</c> together.
/// </summary>
public static class LlmAllowList
{
    /// <summary>The most rows a result holds; the rest are counted (docs/voice.md "The Ledger's Queries as Tools").</summary>
    public const int MostRows = 20;

    /// <summary>The largest result, as JSON, in bytes.</summary>
    public const int LargestResult = 8 * 1024;

    /// <summary>The largest result of a place tool, as JSON, in bytes (docs/voice.md "The Places as Tools").</summary>
    public const int LargestPlaceResult = 2 * 1024;

    /// <summary>The most places a place tool gives.</summary>
    public const int MostPlaces = 3;

    /// <summary>The most places <c>places_at</c> gives; the rest are counted.</summary>
    public const int MostPlacesAt = 10;

    /// <summary>
    /// A tool's result as the allow-list's JSON in UTF-8, within its bound: capped at the most rows its tool gives, then
    /// its rows cut from the end, each counted where the result counts them, until it fits
    /// <see cref="IToolResult{TSelf}.Largest"/>.
    /// </summary>
    public static byte[] BoundedUtf8<T>(T result)
        where T : class, IToolResult<T>
    {
        ArgumentNullException.ThrowIfNull(result);
        result = result.Capped();

        // Serialised straight to UTF-8 and measured as bytes, as the bound is, and again only after a row is cut.
        var json = JsonSerializer.SerializeToUtf8Bytes(result, T.Json);
        while (json.Length > T.Largest && result.CutLast() is { } cut)
        {
            result = cut;
            json = JsonSerializer.SerializeToUtf8Bytes(result, T.Json);
        }

        return json;
    }

    /// <summary>The result <see cref="BoundedUtf8"/> writes, as text, for a reader of it as JSON text.</summary>
    public static string Bounded<T>(T result)
        where T : class, IToolResult<T> => Encoding.UTF8.GetString(BoundedUtf8(result));

    /// <summary>
    /// <paramref name="rows"/> cut to <see cref="MostRows"/>, and <paramref name="more"/> raised by the rows cut, so
    /// that a result counts every row left out.
    /// </summary>
    internal static (IReadOnlyList<T> Rows, int? More) CapRows<T>(IReadOnlyList<T> rows, int? more) => Cap(rows, more, MostRows);

    /// <summary><paramref name="rows"/> cut to <see cref="MostPlaces"/>, the rest dropped uncounted, as a place tool gives them.</summary>
    internal static IReadOnlyList<T> CapPlaces<T>(IReadOnlyList<T> rows) => Cap(rows, null, MostPlaces).Rows;

    /// <summary><paramref name="rows"/> cut to <see cref="MostPlacesAt"/>, and <paramref name="more"/> raised by the rows cut.</summary>
    internal static (IReadOnlyList<T> Rows, int? More) CapPlacesAt<T>(IReadOnlyList<T> rows, int? more) => Cap(rows, more, MostPlacesAt);

    /// <summary>
    /// The state note for the first message (docs/voice.md "The State Note"): built only from the fields' and bands'
    /// enums, its sentence from <see cref="StateNoteTable"/>'s fixed words, cut at 200 characters with ", and more.",
    /// holding no number and no text from the game; null with nothing out of its normal band.
    /// </summary>
    public static string? StateNote(IEnumerable<StateNoteItem> items) => StateNoteTable.Note(items);

    /// <summary>
    /// The situation for the first message (docs/voice.md "The State Note"): "Now: under fire.", from
    /// <see cref="SituationTable"/>'s fixed words alone, holding no number and no text from the game; null with none.
    /// </summary>
    public static string? Situation(Situation? situation) =>
        situation is { } known ? SituationTable.Start + SituationTable.Words[known] + "." : null;

    private static (IReadOnlyList<T> Rows, int? More) Cap<T>(IReadOnlyList<T> rows, int? more, int most) =>
        rows.Count <= most ? (rows, more) : ([.. rows.Take(most)], (more ?? 0) + rows.Count - most);
}

/// <summary>
/// A tool's result that <see cref="LlmAllowList.Bounded"/> writes: its JSON from <see cref="LlmJson"/>, its bound, and
/// how its rows are capped and cut. A result with no rows to cut takes the defaults, and is written whole.
/// </summary>
public interface IToolResult<TSelf>
    where TSelf : class, IToolResult<TSelf>
{
    /// <summary>Its type in <see cref="LlmJson"/>.</summary>
    static abstract JsonTypeInfo<TSelf> Json { get; }

    /// <summary>The largest it may be, as JSON, in bytes.</summary>
    static virtual int Largest => LlmAllowList.LargestResult;

    /// <summary>Itself with its rows cut to the most its tool gives; itself when it has no such cap.</summary>
    TSelf Capped() => (TSelf)this;

    /// <summary>Itself with its last row cut, and counted where it counts the rows left out; null with no row left.</summary>
    TSelf? CutLast() => null;
}

/// <summary>The median and quartiles of a group's rates, in aUEC per hour.</summary>
public sealed record SpreadResult(string Median, string LowerQuartile, string UpperQuartile);

/// <summary>
/// One group of <c>earnings</c>: an activity, a ship or a faction, with its closed runs, profit, hours and pooled rate,
/// and the spread with four runs or more, or each run's rate with fewer.
/// </summary>
/// <param name="RunningCostsOutsideRuns">
/// By ship only: what the ship paid in running costs in the period that counts against no run; null by activity or
/// faction, since such costs belong to none.
/// </param>
/// <param name="ProfitAfterRunningCosts">By ship only: its profit less those costs; null by activity or faction.</param>
public sealed record EarningsGroup(
    string? Activity,
    GameName? Ship,
    GameName? Faction,
    string Runs,
    string Profit,
    string Hours,
    string? Rate,
    SpreadResult? Spread,
    IReadOnlyList<string>? RunRates,
    string? RunningCostsOutsideRuns = null,
    string? ProfitAfterRunningCosts = null);

/// <summary>What <c>earnings</c> returns: the period's groups, largest profit first, and the total of all its runs.</summary>
/// <param name="Period">The period asked for, as the tool takes it, and the month it stands for.</param>
/// <param name="MoreGroups">How many groups are left out past the most rows; null with none.</param>
/// <param name="Note">A note from a fixed set in the code, such as "no run in this period".</param>
/// <param name="Count">How many groups there are, those left out included.</param>
public sealed record EarningsResult(
    string Period,
    string By,
    IReadOnlyList<EarningsGroup> Groups,
    int? MoreGroups,
    string TotalRuns,
    string TotalProfit,
    string TotalHours,
    string? TotalRate,
    string? Note,
    string? Count = null) : IToolResult<EarningsResult>
{
    static JsonTypeInfo<EarningsResult> IToolResult<EarningsResult>.Json => LlmJson.Default.EarningsResult;

    EarningsResult IToolResult<EarningsResult>.Capped()
    {
        var (rows, more) = LlmAllowList.CapRows(Groups, MoreGroups);
        return this with { Groups = rows, MoreGroups = more };
    }

    EarningsResult? IToolResult<EarningsResult>.CutLast() =>
        Groups.Count == 0 ? null : this with { Groups = [.. Groups.SkipLast(1)], MoreGroups = (MoreGroups ?? 0) + 1 };
}

/// <summary>One closed run, as <c>recent_runs</c> and a run's debrief give it.</summary>
/// <param name="Date">The local date its work ended, without the time.</param>
public sealed record RunResult(
    string Activity,
    GameName? Ship,
    GameName? Faction,
    string Date,
    string Profit,
    string Hours,
    string? Rate,
    string RunningCosts);

/// <summary>What <c>recent_runs</c> returns: the latest closed runs, newest first, and how many there are.</summary>
public sealed record RecentRunsResult(IReadOnlyList<RunResult> Runs, string? Note, string? Count = null) : IToolResult<RecentRunsResult>
{
    static JsonTypeInfo<RecentRunsResult> IToolResult<RecentRunsResult>.Json => LlmJson.Default.RecentRunsResult;
}

/// <summary>A ship's running costs of one kind: fuel, ammunition, repair or unknown.</summary>
public sealed record KindCostResult(string Kind, string Amount);

/// <summary>One ship's running costs over the period.</summary>
public sealed record ShipCostResult(
    GameName Ship,
    IReadOnlyList<KindCostResult> ByKind,
    string Total,
    string HoursFlown,
    string? PerHourFlown,
    string AgainstRuns,
    string OutsideRuns);

/// <summary>The running costs of every ship in a period together, the ships left out included.</summary>
public sealed record CostTotalsResult(IReadOnlyList<KindCostResult> ByKind, string Total, string AgainstRuns, string OutsideRuns);

/// <summary>What <c>running_costs</c> returns: each ship's costs, the largest first, how many ships, and their totals.</summary>
/// <param name="Count">How many ships there are, those left out included.</param>
/// <param name="Totals">The costs over every ship, by kind and in all, against runs and outside them; null with no ship.</param>
public sealed record RunningCostsResult(string Period, IReadOnlyList<ShipCostResult> Ships, int? MoreShips, string? Note, string? Count = null, CostTotalsResult? Totals = null)
    : IToolResult<RunningCostsResult>
{
    static JsonTypeInfo<RunningCostsResult> IToolResult<RunningCostsResult>.Json => LlmJson.Default.RunningCostsResult;

    RunningCostsResult IToolResult<RunningCostsResult>.Capped()
    {
        var (rows, more) = LlmAllowList.CapRows(Ships, MoreShips);
        return this with { Ships = rows, MoreShips = more };
    }

    RunningCostsResult? IToolResult<RunningCostsResult>.CutLast() =>
        Ships.Count == 0 ? null : this with { Ships = [.. Ships.SkipLast(1)], MoreShips = (MoreShips ?? 0) + 1 };
}

/// <summary>A run still open: its activity, its costs so far and its age in days.</summary>
public sealed record OpenRunResult(string Activity, string CostsSoFar, string AgeDays);

/// <summary>What <c>ledger_status</c> returns.</summary>
/// <param name="OpenRunsCount">How many runs are open, those left out included.</param>
public sealed record LedgerStatusResult(
    IReadOnlyList<OpenRunResult> OpenRuns,
    int? MoreOpenRuns,
    string SpendingApart,
    string IncomeApart,
    string WaitingForLabel,
    string? OpenRunsCount = null) : IToolResult<LedgerStatusResult>
{
    static JsonTypeInfo<LedgerStatusResult> IToolResult<LedgerStatusResult>.Json => LlmJson.Default.LedgerStatusResult;

    LedgerStatusResult IToolResult<LedgerStatusResult>.Capped()
    {
        var (rows, more) = LlmAllowList.CapRows(OpenRuns, MoreOpenRuns);
        return this with { OpenRuns = rows, MoreOpenRuns = more };
    }

    LedgerStatusResult? IToolResult<LedgerStatusResult>.CutLast() =>
        OpenRuns.Count == 0 ? null : this with { OpenRuns = [.. OpenRuns.SkipLast(1)], MoreOpenRuns = (MoreOpenRuns ?? 0) + 1 };
}

/// <summary>
/// A run's debrief (docs/voice.md "What It Covers"): the run as <c>recent_runs</c> gives it, and with four runs or more
/// of its activity its place by rate among the last ten, itself included, and their median rate.
/// </summary>
/// <param name="Place">The run's place as an ordinal: <c>3rd</c>.</param>
/// <param name="Of">How many runs it was compared with.</param>
public sealed record RunDebriefFigures(RunResult Run, string? Place, string? Of, string? MedianRate);

/// <summary>
/// A session's debrief: its length in the universe, its closed runs (up to five, the most profitable first), their
/// profit and the session's rate, its running costs paid, the legs it flew, and the runs still open and the entries
/// waiting for a label.
/// </summary>
public sealed record SessionDebriefFigures(
    string Hours,
    IReadOnlyList<RunResult> Runs,
    int? MoreRuns,
    string RunsClosed,
    string Profit,
    string? Rate,
    string RunningCosts,
    string Legs,
    string OpenRuns,
    string WaitingForLabel);

/// <summary>
/// The fuel of one kind a route's legs used, as shares of the tank: the spread (median and quartiles) with four legs or
/// more, or each leg's share with fewer.
/// </summary>
public sealed record RouteKindResult(string Kind, string Legs, SpreadResult? Spread, IReadOnlyList<string>? Used)
{
    /// <summary>
    /// The spread said in words, "half of the legs used 10% to 14%", so that the model need work nothing out to say it
    /// as the middle half, which the number check would cut where no result held "half" (#322).
    /// </summary>
    public string? MiddleHalf => Spread is { } spread ? $"half of the legs used {spread.LowerQuartile} to {spread.UpperQuartile}" : null;
}

/// <summary>One route of a ship: its two stops, the legs that count, the fuel of each kind, and the game versions its legs span when more than one.</summary>
public sealed record RouteResult(GameName Ship, GameName From, GameName To, string Legs, IReadOnlyList<RouteKindResult> Kinds, IReadOnlyList<string>? Versions);

/// <summary>How many legs one reason spoiled, the reason from a fixed set in the code.</summary>
public sealed record SpoiledResult(string Reason, string Legs);

/// <summary>
/// A place named to narrow a ledger tool by, as the store names it, with its system: the place found, as
/// <c>last_visit</c> gives it (docs/voice.md "The Ledger's Queries as Tools").
/// </summary>
public sealed record FoundPlaceResult(GameName Place, GameName? System);

/// <summary>What <c>fuel_routes</c> returns: the routes, by ship and each beside its return, and the spoiled legs by reason.</summary>
/// <param name="Ship">The ship asked for with <c>current</c>; null for all.</param>
/// <param name="Count">How many routes there are, those left out included.</param>
/// <param name="FromPlace">The place found for <c>from</c>, first in the result; null when none was named or found.</param>
/// <param name="ToPlace">The place found for <c>to</c>; null when none was named or found.</param>
public sealed record FuelRoutesResult(
    GameName? Ship,
    IReadOnlyList<RouteResult> Routes,
    int? MoreRoutes,
    IReadOnlyList<SpoiledResult> Spoiled,
    string? Note,
    string? Count = null,
    [property: JsonPropertyOrder(-2)] FoundPlaceResult? FromPlace = null,
    [property: JsonPropertyOrder(-1)] FoundPlaceResult? ToPlace = null) : IToolResult<FuelRoutesResult>
{
    static JsonTypeInfo<FuelRoutesResult> IToolResult<FuelRoutesResult>.Json => LlmJson.Default.FuelRoutesResult;

    FuelRoutesResult IToolResult<FuelRoutesResult>.Capped()
    {
        var (rows, more) = LlmAllowList.CapRows(Routes, MoreRoutes);
        return this with { Routes = rows, MoreRoutes = more };
    }

    FuelRoutesResult? IToolResult<FuelRoutesResult>.CutLast() =>
        Routes.Count == 0 ? null : this with { Routes = [.. Routes.SkipLast(1)], MoreRoutes = (MoreRoutes ?? 0) + 1 };
}

/// <summary>
/// The fuel of one kind the next leg usually takes, as shares of the tank: the legs it is drawn from, the median from
/// three legs, the most any used, what is in the tank now, and what would be left after the median and after the most,
/// below 0 when the tank would run dry. With fewer than three legs, each leg's share instead of a median.
/// </summary>
public sealed record UsualKindResult(
    string Kind,
    string Legs,
    string? Median,
    string Most,
    IReadOnlyList<string>? Used,
    string? InTank,
    string? LeftAfterMedian,
    string? LeftAfterMost);

/// <summary>What <c>usual_fuel</c> returns: the ship, the stop it is at and the target, and each kind's figures, or the reason there are none.</summary>
public sealed record UsualFuelResult(GameName? Ship, GameName? From, GameName? To, IReadOnlyList<UsualKindResult> Kinds, string? Note) : IToolResult<UsualFuelResult>
{
    static JsonTypeInfo<UsualFuelResult> IToolResult<UsualFuelResult>.Json => LlmJson.Default.UsualFuelResult;
}

/// <summary>
/// One place from the store of places, as the place tools give it (docs/voice.md "The Places as Tools"): its name, its
/// kind, the name of what it is on or at and of its system, its services by their keys, and its straight-line distance
/// from the player, or the planet or moon both are on or around instead (docs/locations.md "Distances").
/// </summary>
/// <param name="Place">Its name, as the store names it.</param>
/// <param name="Kind">Its kind in words: <c>station</c>, <c>outpost</c>, <c>jump point</c>.</param>
/// <param name="At">What it is on or at, unless that is its system.</param>
/// <param name="Distance">Kilometres to two significant figures: <c>1,200 km</c>.</param>
/// <param name="AlsoAt">The planet or moon both places are on or around, given instead of a distance.</param>
/// <param name="Description">
/// The place's own description from the starmap, cleaned and at most 300 characters: given only on <c>where_is</c>'s
/// first place, and read by the number check for no figure.
/// </param>
public sealed record PlaceResult(
    GameName Place,
    string Kind,
    GameName? At,
    GameName? System,
    IReadOnlyList<string> Services,
    string? Distance,
    GameName? AlsoAt,
    string? Description = null);

/// <summary>What <c>where_is</c> returns: up to three places that match, the closest match first, and its notes.</summary>
/// <param name="PlayerAt">The place the player is at, as the store names it, when known.</param>
/// <param name="Notes">Notes from a fixed set in the code, such as "no such place" or "from an older patch".</param>
public sealed record WhereIsResult(GameName? PlayerAt, IReadOnlyList<PlaceResult> Places, IReadOnlyList<string>? Notes) : IToolResult<WhereIsResult>
{
    static JsonTypeInfo<WhereIsResult> IToolResult<WhereIsResult>.Json => LlmJson.Default.WhereIsResult;

    static int IToolResult<WhereIsResult>.Largest => LlmAllowList.LargestPlaceResult;

    WhereIsResult IToolResult<WhereIsResult>.Capped() => this with { Places = LlmAllowList.CapPlaces(Places) };

    WhereIsResult? IToolResult<WhereIsResult>.CutLast() => Places.Count == 0 ? null : this with { Places = [.. Places.SkipLast(1)] };
}

/// <summary>
/// What <c>nearest</c> returns: the services and the kind asked for, the place searched around, where the player is or
/// the place named, then up to three other places of that kind that offer every service, the closest first.
/// </summary>
/// <param name="Services">The services' keys asked for, each a place must offer; empty with a kind alone.</param>
/// <param name="Kind">The kind asked for, as the tool's enum names it (<c>jump_point</c>); null for any.</param>
/// <param name="NearPlace">The place named to search around, with no distance of its own; null without one.</param>
public sealed record NearestResult(
    IReadOnlyList<string> Services,
    string? Kind,
    GameName? PlayerAt,
    IReadOnlyList<PlaceResult> Places,
    IReadOnlyList<string>? Notes,
    PlaceResult? NearPlace = null) : IToolResult<NearestResult>
{
    static JsonTypeInfo<NearestResult> IToolResult<NearestResult>.Json => LlmJson.Default.NearestResult;

    static int IToolResult<NearestResult>.Largest => LlmAllowList.LargestPlaceResult;

    NearestResult IToolResult<NearestResult>.Capped() => this with { Places = LlmAllowList.CapPlaces(Places) };

    NearestResult? IToolResult<NearestResult>.CutLast() => Places.Count == 0 ? null : this with { Places = [.. Places.SkipLast(1)] };
}

/// <summary>
/// What <c>distance</c> returns: the two places found, with no distance of their own, then the distance between them,
/// or the planet or moon both are on or around instead. A place not found is null, and the note says so.
/// </summary>
/// <remarks>It holds two places, and so is within <see cref="LlmAllowList.LargestPlaceResult"/> with nothing to cut.</remarks>
public sealed record DistanceResult(PlaceResult? FromPlace, PlaceResult? ToPlace, string? Distance, GameName? AlsoAt, IReadOnlyList<string>? Notes)
    : IToolResult<DistanceResult>
{
    static JsonTypeInfo<DistanceResult> IToolResult<DistanceResult>.Json => LlmJson.Default.DistanceResult;

    static int IToolResult<DistanceResult>.Largest => LlmAllowList.LargestPlaceResult;
}

/// <summary>
/// What <c>where_am_i</c> returns: the place the player's last jump arrived at, as <c>where_is</c> gives its first place,
/// with its description and no distance, and the name of the jurisdiction the player last entered, each when known.
/// </summary>
/// <param name="Jurisdiction">The jurisdiction's name as <c>Game.log</c> gives it: <c>UEE</c>, <c>People's Alliance</c>.</param>
public sealed record WhereAmIResult(PlaceResult? Place, GameName? Jurisdiction, IReadOnlyList<string>? Notes);

/// <summary>One place under a body, as <c>places_at</c> gives it: its name, its kind in words, and what it is on or at when that is not the body.</summary>
public sealed record PlaceUnderResult(GameName Place, string Kind, GameName? At);

/// <summary>
/// What <c>places_at</c> returns: the body matched, the kind and the service asked for, then at most 10 places the
/// starmap shows under it, ordered by kind and then name, and the count of the rest.
/// </summary>
/// <param name="BodyPlace">The place matched for the name given, with no distance; null when none was found.</param>
/// <param name="More">How many places past the cap were left out; null with none.</param>
/// <param name="Count">How many places there are under the body, those left out included; null with no body found.</param>
public sealed record PlacesAtResult(
    PlaceResult? BodyPlace,
    string? Kind,
    string? Service,
    IReadOnlyList<PlaceUnderResult> Places,
    int? More,
    IReadOnlyList<string>? Notes,
    string? Count = null) : IToolResult<PlacesAtResult>
{
    static JsonTypeInfo<PlacesAtResult> IToolResult<PlacesAtResult>.Json => LlmJson.Default.PlacesAtResult;

    static int IToolResult<PlacesAtResult>.Largest => LlmAllowList.LargestPlaceResult;

    PlacesAtResult IToolResult<PlacesAtResult>.Capped()
    {
        var (rows, more) = LlmAllowList.CapPlacesAt(Places, More);
        return this with { Places = rows, More = more };
    }

    PlacesAtResult? IToolResult<PlacesAtResult>.CutLast() =>
        Places.Count == 0 ? null : this with { Places = [.. Places.SkipLast(1)], More = (More ?? 0) + 1 };
}

/// <summary>
/// What <c>last_visit</c> returns: the place found, as the store names it, with its system, then the local date of the
/// last arrival at it or at a place under it, without the time, the days since, the ship, and how many visits there
/// were. Or a note: "no such place", "never visited" or "no place data".
/// </summary>
public sealed record LastVisitResult(GameName? Place, GameName? System, string? Date, string? DaysAgo, GameName? Ship, string? Visits, string? Note);

/// <summary>
/// The running costs paid at one stop, as <c>costs_by_stop</c> gives them: the player's own past payments, never a price
/// per unit or the market's.
/// </summary>
/// <param name="Stop">The stop's name, through the store of places; <c>no stop</c> for those before the session's first arrival.</param>
/// <param name="Kind">The kind asked for: <c>fuel</c>, <c>repair</c>, <c>ammunition</c>, or <c>any</c>.</param>
/// <param name="Median">The median payment, in aUEC.</param>
/// <param name="Last">The local date of the last payment, without the time.</param>
public sealed record StopCostResult(GameName Stop, string Kind, string Payments, string Total, string Median, string Last);

/// <summary>
/// What <c>costs_by_stop</c> returns: the stops where the player paid running costs of the kind asked for, the most paid
/// first, the payments of unknown kind at those stops when a kind was asked for, and the notes, always "your own past
/// payments, not today's prices".
/// </summary>
/// <param name="UnknownPayments">How many payments of unknown kind were made at the stops given; null with none, or for <c>any</c>.</param>
/// <param name="Count">How many stops there are, those left out included.</param>
/// <param name="TotalPayments">The payments at every stop, those left out included; null with no stop.</param>
/// <param name="TotalPaid">What they came to, in aUEC; null with no stop.</param>
/// <param name="Place">The place named and found, first in the result; null when none was named or found.</param>
/// <param name="System">The system of <paramref name="Place"/>.</param>
public sealed record CostsByStopResult(
    string Period,
    string Kind,
    IReadOnlyList<StopCostResult> Stops,
    int? MoreStops,
    string? UnknownPayments,
    IReadOnlyList<string> Notes,
    string? Count = null,
    string? TotalPayments = null,
    string? TotalPaid = null,
    [property: JsonPropertyOrder(-2)] GameName? Place = null,
    [property: JsonPropertyOrder(-1)] GameName? System = null) : IToolResult<CostsByStopResult>
{
    static JsonTypeInfo<CostsByStopResult> IToolResult<CostsByStopResult>.Json => LlmJson.Default.CostsByStopResult;

    CostsByStopResult IToolResult<CostsByStopResult>.Capped()
    {
        var (rows, more) = LlmAllowList.CapRows(Stops, MoreStops);
        return this with { Stops = rows, MoreStops = more };
    }

    CostsByStopResult? IToolResult<CostsByStopResult>.CutLast() =>
        Stops.Count == 0 ? null : this with { Stops = [.. Stops.SkipLast(1)], MoreStops = (MoreStops ?? 0) + 1 };
}

/// <summary>
/// One place's earnings, as <c>earnings_by_place</c> gives them: a stop, through the store of places, or a planet or moon
/// the stops are on or around, with the runs whose work ended there, their profit, hours and pooled rate.
/// </summary>
/// <param name="Stop">The stop's name; <c>no stop</c> for the runs with none. Null for a body's group.</param>
/// <param name="Body">The planet's or moon's name, as the store names it; null for a stop's group.</param>
public sealed record PlaceEarningsResult(GameName? Stop, GameName? Body, string Runs, string Profit, string Hours, string? Rate);

/// <summary>What <c>earnings_by_place</c> returns: the period's places, the largest profit first.</summary>
/// <param name="By"><c>stop</c> or <c>body</c>.</param>
/// <param name="MorePlaces">How many places are left out past the most rows; null with none.</param>
/// <param name="Count">How many places there are, those left out included.</param>
/// <param name="Place">The place named and found, first in the result; null when none was named or found.</param>
/// <param name="System">The system of <paramref name="Place"/>.</param>
public sealed record EarningsByPlaceResult(
    string Period,
    string By,
    IReadOnlyList<PlaceEarningsResult> Places,
    int? MorePlaces,
    string? Note,
    string? Count = null,
    [property: JsonPropertyOrder(-2)] GameName? Place = null,
    [property: JsonPropertyOrder(-1)] GameName? System = null) : IToolResult<EarningsByPlaceResult>
{
    static JsonTypeInfo<EarningsByPlaceResult> IToolResult<EarningsByPlaceResult>.Json => LlmJson.Default.EarningsByPlaceResult;

    EarningsByPlaceResult IToolResult<EarningsByPlaceResult>.Capped()
    {
        var (rows, more) = LlmAllowList.CapRows(Places, MorePlaces);
        return this with { Places = rows, MorePlaces = more };
    }

    EarningsByPlaceResult? IToolResult<EarningsByPlaceResult>.CutLast() =>
        Places.Count == 0 ? null : this with { Places = [.. Places.SkipLast(1)], MorePlaces = (MorePlaces ?? 0) + 1 };
}

/// <summary>
/// One leg of a day, as <c>day_route</c> gives it: its ship, its two stops through the store of places, and its
/// hydrogen used as a share of the tank, or the reason it was spoiled; never its time.
/// </summary>
/// <param name="From">The stop it left; null when it has no name.</param>
/// <param name="To">The stop it reached; null when it has no name or was cut short.</param>
/// <param name="Hydrogen">Its hydrogen used: <c>12%</c>; null when spoiled or with no reading.</param>
/// <param name="Spoiled">The reason it is in no figure, from a fixed set in the code; null for a leg that counts.</param>
public sealed record DayLegResult(GameName? Ship, GameName? From, GameName? To, string? Hydrogen, string? Spoiled);

/// <summary>What <c>day_route</c> returns: the period asked for, and its legs in the order flown, with no time of day.</summary>
/// <param name="Period">The period asked for, as the tool takes it, which for <c>day_route</c> is only <c>today</c> or <c>yesterday</c>.</param>
/// <param name="MoreLegs">How many legs are left out past the most rows; null with none.</param>
/// <param name="Count">How many legs there are, those left out included.</param>
public sealed record DayRouteResult(string Period, IReadOnlyList<DayLegResult> Legs, int? MoreLegs, string? Note, string? Count = null) : IToolResult<DayRouteResult>
{
    static JsonTypeInfo<DayRouteResult> IToolResult<DayRouteResult>.Json => LlmJson.Default.DayRouteResult;

    DayRouteResult IToolResult<DayRouteResult>.Capped()
    {
        var (rows, more) = LlmAllowList.CapRows(Legs, MoreLegs);
        return this with { Legs = rows, MoreLegs = more };
    }

    DayRouteResult? IToolResult<DayRouteResult>.CutLast() =>
        Legs.Count == 0 ? null : this with { Legs = [.. Legs.SkipLast(1)], MoreLegs = (MoreLegs ?? 0) + 1 };
}

/// <summary>
/// What <c>hydrogen_at_this_burn</c> returns: the ship the player sits in, the hydrogen in the tank as a share, and
/// how long it lasts at the current burn, rounded as it is to be spoken (<see cref="Figures.Duration"/>). Or a note:
/// "no ship seated", "not flying as pilot", "landed" or "no reading at this burn".
/// </summary>
public sealed record EnduranceResult(GameName? Ship, string? InTank, string? Lasts, string? Note);

/// <summary>
/// One field of a status tool: its figure, rounded as it is to be spoken, and its band (docs/voice.md "The Bands").
/// A field the layer holds no value for has the band <c>unknown</c> and no figure; one whose thresholds are not yet set
/// has its figure and no band; one that is a state, such as <c>breathable</c>, has its band and no figure.
/// </summary>
public sealed record StatusField(string? Figure, string? Band)
{
    /// <summary>A field the app can't read, said as not known, never as well.</summary>
    public static StatusField Unknown { get; } = new(null, StatusBands.Unknown);

    /// <summary>The field for <paramref name="value"/>: its figure and its band, or <see cref="Unknown"/> with no value.</summary>
    public static StatusField Of(double? value, Func<double, string> figure, FieldBands? bands = null) =>
        value is { } read ? new(figure(read), bands?.Of(read)) : Unknown;

    /// <summary>A state as its band, with no figure: <c>yes</c> or <c>no</c>, or <see cref="Unknown"/> with none.</summary>
    public static StatusField State(string? state) => state is null ? Unknown : new(null, state);
}

/// <summary>
/// What <c>player_status</c> returns: the player's character now, each field with its figure and its band. Or the note
/// "no stream", with no field.
/// </summary>
/// <param name="Food">The game's <c>hunger</c>, a share of how fed the character is.</param>
/// <param name="Drink">The game's <c>thirst</c>, a share of how watered the character is.</param>
/// <param name="Breathable"><c>yes</c> or <c>no</c>: the air where the player is.</param>
/// <param name="CrimeStat">The crime stat's level, on 5.0; <c>unknown</c> on a build with none.</param>
public sealed record PlayerStatusResult(
    StatusField? Health = null,
    StatusField? Oxygen = null,
    StatusField? Food = null,
    StatusField? Drink = null,
    StatusField? BodyTemperature = null,
    StatusField? HeartRate = null,
    StatusField? Breathable = null,
    StatusField? OutsideTemperature = null,
    StatusField? CrimeStat = null,
    string? Note = null);

/// <summary>A warning light that is lit: its system's word, from <see cref="StatusBands.WarningWords"/>, and its level.</summary>
/// <param name="Light">The system's word, such as <c>shields</c>.</param>
/// <param name="Level"><c>minor</c> or <c>major</c>.</param>
public sealed record ShipWarning(string Light, string Level);

/// <summary>
/// What <c>ship_status</c> returns: the ship the player sits in, and each field with its state or its figure. Or the
/// note "no stream" or "no ship seated", with no field.
/// </summary>
/// <param name="Power">The power plant: <c>on</c> or <c>off</c>.</param>
/// <param name="ShieldPower">The shields' power: <c>on</c> or <c>off</c>.</param>
/// <param name="Gear"><c>down</c>, <c>up</c> or <c>moving</c>.</param>
/// <param name="Vtol"><c>on</c>, <c>off</c> or <c>moving</c>.</param>
/// <param name="Landed"><c>yes</c> or <c>no</c>.</param>
/// <param name="Warnings">Only the lights lit, in the stream's order; empty with none.</param>
/// <param name="Count">How many lights are lit; <c>unknown</c> when a light's state is not known, so that an empty list is never said as all clear when it was not read.</param>
/// <param name="Hull">The hull, on 5.0; <c>unknown</c> on a build with none.</param>
/// <param name="Shields">The shields' level, on 5.0; <c>unknown</c> on a build with none.</param>
public sealed record ShipStatusResult(
    GameName? Ship = null,
    StatusField? Power = null,
    StatusField? ShieldPower = null,
    StatusField? Gear = null,
    StatusField? Vtol = null,
    StatusField? Landed = null,
    IReadOnlyList<ShipWarning>? Warnings = null,
    string? Count = null,
    StatusField? Hydrogen = null,
    StatusField? Quantum = null,
    StatusField? Decoys = null,
    StatusField? Noise = null,
    StatusField? Hull = null,
    StatusField? Shields = null,
    string? Note = null);

/// <summary>
/// A field of the state note (docs/voice.md "The State Note"): a vital, the hull or the shields, or a system's warning
/// light. The note is built from these and <see cref="StateNoteBand"/> alone, so that no text from the game can enter it.
/// </summary>
public enum StateNoteField
{
    Health,
    Oxygen,
    BodyTemperature,
    HeartRate,
    Hull,
    Shields,
    Food,
    Drink,
    PowerWarning,
    WeaponsWarning,
    ThrustersWarning,
    ShieldsWarning,
    CoolersWarning,
    QuantumDriveWarning,
    RadarWarning,
}

/// <summary>A band out of the normal one, as the state note names it: a vital's or the hull's, or a warning light's level.</summary>
public enum StateNoteBand
{
    Low,
    Cold,
    Hot,
    High,
    Minor,
    Major,
}

/// <summary>One item of the state note: a field out of its normal band.</summary>
public readonly record struct StateNoteItem(StateNoteField Field, StateNoteBand Band)
{
    /// <summary>Its words in the note, from the fixed table; null for a pairing the note never holds, such as health <c>major</c>.</summary>
    public string? Phrase => StateNoteTable.Phrases.GetValueOrDefault(this);
}

/// <summary>
/// The state note's fixed table and its order (docs/voice.md "The State Note"): each item's words, and the place of its
/// kind in the note, so that what the limit drops is what matters least.
/// </summary>
public static class StateNoteTable
{
    /// <summary>The longest note, the sentence's start and end included: about 50 tokens.</summary>
    public const int Longest = 200;

    /// <summary>How the note starts.</summary>
    public const string Start = "Not well now: ";

    /// <summary>How a note ends when items were dropped to fit <see cref="Longest"/>.</summary>
    public const string AndMore = ", and more.";

    /// <summary>Each warning light the note names, by its key as the stream names it; <c>prox</c>, <c>hit</c> and <c>misl</c> are left out.</summary>
    public static IReadOnlyDictionary<string, StateNoteField> Warnings { get; } = new Dictionary<string, StateNoteField>(StringComparer.Ordinal)
    {
        ["pwr"] = StateNoteField.PowerWarning,
        ["wpn"] = StateNoteField.WeaponsWarning,
        ["thr"] = StateNoteField.ThrustersWarning,
        ["shld"] = StateNoteField.ShieldsWarning,
        ["cool"] = StateNoteField.CoolersWarning,
        ["qdrv"] = StateNoteField.QuantumDriveWarning,
        ["radr"] = StateNoteField.RadarWarning,
    };

    /// <summary>Every item the note may hold, with its words.</summary>
    public static IReadOnlyDictionary<StateNoteItem, string> Phrases { get; } = BuildPhrases();

    /// <summary>
    /// The note for <paramref name="items"/>: "Not well now: heart rate high, shields warning (major).", its items in the
    /// note's order and cut to <see cref="Longest"/> with <see cref="AndMore"/>; null with no item, so that all well costs
    /// nothing. It holds no number.
    /// </summary>
    /// <exception cref="ArgumentException">An item is a pairing the note never holds.</exception>
    internal static string? Note(IEnumerable<StateNoteItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var phrases = items
            .Distinct()
            .OrderBy(Rank)
            .ThenBy(item => item.Field)
            .ThenBy(item => item.Band)
            .Select(item => item.Phrase ?? throw new ArgumentException($"The state note holds no {item.Field} {item.Band}", nameof(items)))
            .ToList();
        if (phrases.Count == 0)
        {
            return null;
        }

        var whole = Start + string.Join(", ", phrases) + ".";
        if (whole.Length <= Longest)
        {
            return whole;
        }

        // The first item that does not fit, and every one after it, is dropped, and the note says so.
        var text = Start + phrases[0];
        foreach (var phrase in phrases.Skip(1))
        {
            if (text.Length + 2 + phrase.Length + AndMore.Length > Longest)
            {
                break;
            }

            text += ", " + phrase;
        }

        return text + AndMore;
    }

    /// <summary>
    /// The place of an item's kind: the vitals but food and drink, then the hull and shields, then the major warnings,
    /// then food and drink, then the minor warnings, so that what bears on the next minutes comes first.
    /// </summary>
    private static int Rank(StateNoteItem item) => item.Field switch
    {
        StateNoteField.Health or StateNoteField.Oxygen or StateNoteField.BodyTemperature or StateNoteField.HeartRate => 0,
        StateNoteField.Hull or StateNoteField.Shields => 1,
        StateNoteField.Food or StateNoteField.Drink => 3,
        _ => item.Band == StateNoteBand.Major ? 2 : 4,
    };

    private static Dictionary<StateNoteItem, string> BuildPhrases()
    {
        var phrases = new Dictionary<StateNoteItem, string>
        {
            [new(StateNoteField.Health, StateNoteBand.Low)] = "health low",
            [new(StateNoteField.Oxygen, StateNoteBand.Low)] = "oxygen low",
            [new(StateNoteField.BodyTemperature, StateNoteBand.Cold)] = "body temperature cold",
            [new(StateNoteField.BodyTemperature, StateNoteBand.Hot)] = "body temperature hot",
            [new(StateNoteField.HeartRate, StateNoteBand.High)] = "heart rate high",
            [new(StateNoteField.Hull, StateNoteBand.Low)] = "hull low",
            [new(StateNoteField.Shields, StateNoteBand.Low)] = "shields low",
            [new(StateNoteField.Food, StateNoteBand.Low)] = "food low",
            [new(StateNoteField.Drink, StateNoteBand.Low)] = "drink low",
        };
        (StateNoteField Field, string System)[] systems =
        [
            (StateNoteField.PowerWarning, "power"),
            (StateNoteField.WeaponsWarning, "weapons"),
            (StateNoteField.ThrustersWarning, "thrusters"),
            (StateNoteField.ShieldsWarning, "shields"),
            (StateNoteField.CoolersWarning, "coolers"),
            (StateNoteField.QuantumDriveWarning, "quantum drive"),
            (StateNoteField.RadarWarning, "radar"),
        ];
        foreach (var (field, system) in systems)
        {
            phrases[new(field, StateNoteBand.Major)] = $"{system} warning (major)";
            phrases[new(field, StateNoteBand.Minor)] = $"{system} warning (minor)";
        }

        return phrases;
    }
}

/// <summary>
/// The moment the player is in, which sets how Mags speaks and never what it says (docs/voice.md "The State Note",
/// docs/crew-member.md "The Tone From the Situation"), in the order the first that holds is chosen.
/// </summary>
public enum Situation
{
    UnderFire,
    JustDied,
    FuelLow,
    JustPaid,
    InPort,
    InFlight,
    OnFoot,
}

/// <summary>The situation's fixed words, the only text of it that is sent.</summary>
public static class SituationTable
{
    /// <summary>How the situation's sentence starts.</summary>
    public const string Start = "Now: ";

    /// <summary>Each situation's words.</summary>
    public static IReadOnlyDictionary<Situation, string> Words { get; } = new Dictionary<Situation, string>
    {
        [Situation.UnderFire] = "under fire",
        [Situation.JustDied] = "just died",
        [Situation.FuelLow] = "fuel low",
        [Situation.JustPaid] = "just paid",
        [Situation.InPort] = "in port",
        [Situation.InFlight] = "in flight",
        [Situation.OnFoot] = "on foot",
    };
}

/// <summary>
/// The state now, as one read gives it as an exchange starts: the state note's items, and the situation, null with no
/// stream or no game running.
/// </summary>
public sealed record StateNow(IReadOnlyList<StateNoteItem> Items, Situation? Situation = null)
{
    /// <summary>Nothing out of its band, and no situation.</summary>
    public static StateNow None { get; } = new([]);
}

/// <summary>A tool's input the code refused, so that no query ran: the reason from a fixed set in the code.</summary>
internal sealed record ToolError(string Error);

/// <summary>
/// The source-generated JSON context of the allow-list's records, and of nothing else, so that a tool result can hold
/// only their fields. Names are written in snake case, and a field with no value is left out.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(EarningsResult))]
[JsonSerializable(typeof(RecentRunsResult))]
[JsonSerializable(typeof(RunningCostsResult))]
[JsonSerializable(typeof(LedgerStatusResult))]
[JsonSerializable(typeof(FuelRoutesResult))]
[JsonSerializable(typeof(UsualFuelResult))]
[JsonSerializable(typeof(WhereIsResult))]
[JsonSerializable(typeof(NearestResult))]
[JsonSerializable(typeof(DistanceResult))]
[JsonSerializable(typeof(PlacesAtResult))]
[JsonSerializable(typeof(WhereAmIResult))]
[JsonSerializable(typeof(LastVisitResult))]
[JsonSerializable(typeof(CostsByStopResult))]
[JsonSerializable(typeof(EarningsByPlaceResult))]
[JsonSerializable(typeof(DayRouteResult))]
[JsonSerializable(typeof(EnduranceResult))]
[JsonSerializable(typeof(PlayerStatusResult))]
[JsonSerializable(typeof(ShipStatusResult))]
[JsonSerializable(typeof(ToolError))]
[JsonSerializable(typeof(RunDebriefFigures))]
[JsonSerializable(typeof(SessionDebriefFigures))]
internal sealed partial class LlmJson : JsonSerializerContext;
