using System.Text.Json;
using System.Text.RegularExpressions;
using Quartermaster.Voice.Phrases;

namespace Quartermaster.Voice.Llm;

/// <summary>A tool as the request names it: its name, what it is for, and its input's schema as JSON.</summary>
public sealed record ToolDefinition(string Name, string Description, string InputSchema);

/// <summary>How <c>earnings</c> groups the runs.</summary>
public enum EarningsBy
{
    Activity,
    Ship,
    Faction,
}

/// <summary>
/// A period as the tools take it: <c>all</c>, <c>this_month</c>, <c>last_month</c>, or a month as <c>YYYY-MM</c>, in
/// the PC's local time (docs/voice.md "The Ledger's Queries as Tools").
/// </summary>
public sealed record LedgerPeriod(string Value)
{
    public const string All = "all";
    public const string ThisMonth = "this_month";
    public const string LastMonth = "last_month";
}

/// <summary>A call of a tool, its input checked by the code; a case of its own for each tool, and for one refused.</summary>
public abstract record ToolCall(string Id, string Name);

public sealed record EarningsCall(string Id, LedgerPeriod Period, EarningsBy By) : ToolCall(Id, LlmTools.Earnings);

/// <param name="Activity">One of the four activities, or null for any.</param>
public sealed record RecentRunsCall(string Id, int Count, string? Activity) : ToolCall(Id, LlmTools.RecentRuns);

public sealed record RunningCostsCall(string Id, LedgerPeriod Period) : ToolCall(Id, LlmTools.RunningCosts);

public sealed record LedgerStatusCall(string Id) : ToolCall(Id, LlmTools.LedgerStatus);

/// <param name="CurrentShip">Only the ship the player sits in; else every ship.</param>
public sealed record FuelRoutesCall(string Id, bool CurrentShip, string? From = null, string? To = null) : ToolCall(Id, LlmTools.FuelRoutes);

public sealed record UsualFuelCall(string Id) : ToolCall(Id, LlmTools.UsualFuel);

public sealed record HydrogenCall(string Id) : ToolCall(Id, LlmTools.HydrogenAtThisBurn);

/// <param name="Place">The name as the player said it, at most 64 characters, matched against the store of places alone.</param>
public sealed record LastVisitCall(string Id, string Place) : ToolCall(Id, LlmTools.LastVisit);

/// <param name="Yesterday">Yesterday, in the PC's local time; else today.</param>
public sealed record DayRouteCall(string Id, bool Yesterday) : ToolCall(Id, LlmTools.DayRoute);

/// <param name="ByBody">By the planet or moon a stop is on or around; else by the stop.</param>
public sealed record EarningsByPlaceCall(string Id, LedgerPeriod Period, bool ByBody, string? Place = null) : ToolCall(Id, LlmTools.EarningsByPlace);

/// <param name="Kind">One of <see cref="LlmTools.CostKinds"/>.</param>
public sealed record CostsByStopCall(string Id, LedgerPeriod Period, string Kind, string? Place = null) : ToolCall(Id, LlmTools.CostsByStop);

/// <param name="Place">The name as the player said it, at most 64 characters, matched against the store of places alone (#169).</param>
public sealed record WhereIsCall(string Id, string Place) : ToolCall(Id, LlmTools.WhereIs);

/// <param name="Services">0 to 3 of <see cref="LlmTools.Services"/>, each a place must offer, none twice.</param>
/// <param name="Kind">One of <see cref="LlmTools.Kinds"/>, or null for any; given when no service is.</param>
/// <param name="Near">A place's name to search around, as the player said it; null for where the player is.</param>
public sealed record NearestCall(string Id, IReadOnlyList<string> Services, string? Kind, string? Near = null) : ToolCall(Id, LlmTools.Nearest);

/// <param name="From">The first place's name, as the player said it.</param>
/// <param name="To">The second place's name, as the player said it.</param>
public sealed record DistanceCall(string Id, string From, string To) : ToolCall(Id, LlmTools.Distance);

/// <param name="Body">The place's name, as the player said it.</param>
/// <param name="Kind">One of <see cref="LlmTools.Kinds"/>, or null for any.</param>
/// <param name="Service">One of <see cref="LlmTools.Services"/>, or null for any.</param>
public sealed record PlacesAtCall(string Id, string Body, string? Kind, string? Service) : ToolCall(Id, LlmTools.PlacesAt);

public sealed record WhereAmICall(string Id) : ToolCall(Id, LlmTools.WhereAmI);

/// <summary>A game action the LLM chose, found among the phrase table's actions (GAME-11).</summary>
public sealed record GameActionCall(string Id, FixedPhrase Phrase) : ToolCall(Id, LlmTools.GameAction);

/// <summary>A call the code refused, so that no query runs: its reason is from a fixed set in the code.</summary>
public sealed record RefusedCall(string Id, string Name, string Reason) : ToolCall(Id, Name);

/// <summary>
/// The ledger's queries as the LLM's tools (docs/voice.md "The Ledger's Queries as Tools"). No parameter is free text:
/// each is an enum, a month or a small count, written as the tool's schema and checked here before a query runs, so
/// that a query never searches the ledger for text. The exceptions are a place's name, at most 64 characters, matched
/// against the store of places alone (#169): the place tools', <c>last_visit</c>'s, and the optional place of
/// <c>costs_by_stop</c>, <c>earnings_by_place</c> and <c>fuel_routes</c>, which search the ledger only for the store's
/// entity names. A call that fails a check is refused with its reason, and runs no query.
/// </summary>
public static partial class LlmTools
{
    public const string Earnings = "earnings";
    public const string RecentRuns = "recent_runs";
    public const string RunningCosts = "running_costs";
    public const string LedgerStatus = "ledger_status";
    public const string FuelRoutes = "fuel_routes";
    public const string UsualFuel = "usual_fuel";
    public const string LastVisit = "last_visit";
    public const string CostsByStop = "costs_by_stop";
    public const string EarningsByPlace = "earnings_by_place";
    public const string DayRoute = "day_route";
    public const string GameAction = "game_action";
    public const string WhereIs = "where_is";
    public const string Nearest = "nearest";
    public const string Distance = "distance";
    public const string PlacesAt = "places_at";
    public const string WhereAmI = "where_am_i";
    public const string HydrogenAtThisBurn = "hydrogen_at_this_burn";

    /// <summary>The most runs <c>recent_runs</c> gives.</summary>
    public const int MostRecentRuns = 5;

    /// <summary>The longest name a place tool takes (#169); a longer one is refused.</summary>
    public const int LongestPlace = 64;

    /// <summary>
    /// The services <c>nearest</c> takes, the keys of docs/locations.md "What Is Kept"; a test checks that they are
    /// <c>Quartermaster.Places.Services.All</c>, which voice does not reference.
    /// </summary>
    public static IReadOnlyList<string> Services { get; } =
        ["vehicle_services", "docking", "medical", "refinery", "cargo", "weapons", "ship_items", "armour", "clothing", "buy_ship", "rent_ship", "hangar", "landing_pad", "garage", "food"];

    /// <summary>
    /// The kinds of place <c>nearest</c> takes, in snake case; a test checks each against <c>Quartermaster.Places.PlaceKind</c>,
    /// which voice does not reference.
    /// </summary>
    public static IReadOnlyList<string> Kinds { get; } =
        ["city", "station", "outpost", "asteroid", "jump_point", "point_of_interest", "planet", "moon"];

    /// <summary>The most services <c>nearest</c> takes at once.</summary>
    public const int MostServices = 3;

    /// <summary>The kinds of running cost <c>costs_by_stop</c> takes; <c>any</c> is every kind, unknown included.</summary>
    public static IReadOnlyList<string> CostKinds { get; } = ["fuel", "repair", "ammunition", "any"];

    /// <summary>The activities, as the ledger names them.</summary>
    public static IReadOnlyList<string> Activities { get; } = ["contract", "trade", "mining", "salvage"];

    private const string Period = """
        {"type": "string", "description": "all, this_month, last_month, or a month as YYYY-MM, in the player's local time", "pattern": "^(all|this_month|last_month|[0-9]{4}-(0[1-9]|1[0-2]))$"}
        """;

    /// <summary>The ledger's six queries, as each request lists them.</summary>
    public static IReadOnlyList<ToolDefinition> Ledger { get; } =
    [
        new(
            Earnings,
            "What the player's closed runs earned in a period, grouped by activity, ship or faction: for each group its runs, profit, hours, pooled rate per hour, and the spread of its runs' rates; by ship, also the ship's running costs outside runs in the period (running_costs_outside_runs) and its profit after them (profit_after_running_costs); then how many groups there are (count) and the total of the period.",
            $$$"""{"type": "object", "properties": {"period": {{{Period}}}, "by": {"type": "string", "enum": ["activity", "ship", "faction"]}}, "required": ["period", "by"], "additionalProperties": false}"""),
        new(
            RecentRuns,
            "The player's latest closed runs, newest first: each one's activity, ship, faction, the date its work ended, profit, hours, rate and the running costs counted against it; then how many runs it gives (count).",
            """{"type": "object", "properties": {"count": {"type": "integer", "minimum": 1, "maximum": 5}, "activity": {"type": "string", "enum": ["contract", "trade", "mining", "salvage", "any"]}}, "required": ["count", "activity"], "additionalProperties": false}"""),
        new(
            RunningCosts,
            "Each ship's running costs in a period: by kind (fuel, ammunition, repair, unknown) and in all, its hours flown, its cost per hour flown, and how much counted against runs and how much fell outside them; then how many ships (count) and the same totals over every ship (totals).",
            $$$"""{"type": "object", "properties": {"period": {{{Period}}}}, "required": ["period"], "additionalProperties": false}"""),
        new(
            LedgerStatus,
            "The runs still open with their costs so far and age in days, and how many are open (open_runs_count), the spending and income kept apart from the runs, and how many entries wait for the player's label, so that an answer can say what the figures leave out.",
            """{"type": "object", "properties": {}, "additionalProperties": false}"""),
        new(
            FuelRoutes,
            "The fuel the player's ships used between stops, as shares of the tank: for each route of the ship the player sits in (current) or of every ship (all), its two stops, the legs flown, and for hydrogen and quantum fuel the median and quartiles of a leg's use, or each leg's use with fewer than four; then how many routes there are (count), and the legs left out, counted by reason. With from or to, the places found come first (from_place, to_place), and only the routes with an end there are given.",
            $$$"""{"type": "object", "properties": {"ship": {"type": "string", "enum": ["current", "all"]}, "from": {{{PlaceName("a place at one end of the route, as the player said it; the routes with an end on or around it are kept; leave it out for any")}}}, "to": {{{PlaceName("a place at the other end, as the player said it; with from, only the routes between the two, either way; leave it out for any")}}}}, "required": ["ship"], "additionalProperties": false}"""),
        new(
            UsualFuel,
            "Whether the ship the player sits in has the fuel for the trip from the stop it is at to the quantum target set now: for hydrogen and quantum fuel, the legs of that route it has flown, the median and the most a leg used, what is in the tank now, and what would be left after each, below 0% when the tank would run dry; or the reason there is no reading. The game gives the ship, the stop and the target, so it takes no parameter.",
            """{"type": "object", "properties": {}, "additionalProperties": false}"""),
        new(
            LastVisit,
            "When the player last arrived at a place, or at any place on or around it: the place found, its system, the date of the last visit, the days since, the ship, and how many visits the ledger holds.",
            $$$"""{"type": "object", "properties": {"place": {{{PlaceName("the place's name as the player said it")}}}}, "required": ["place"], "additionalProperties": false}"""),
        new(
            CostsByStop,
            "Where the player paid running costs of a kind in a period, by stop, the most paid first: each stop's name, the payments, their total, the median payment and the date of the last; then how many stops there are (count), the payments at every stop together (total_payments) and what they came to (total_paid), and, for a kind, how many payments at those stops have no kind yet. With a place, the place found comes first (place, system), and only the stops on or around it are given. These are the player's own past payments, never today's prices.",
            $$$"""{"type": "object", "properties": {"period": {{{Period}}}, "kind": {"type": "string", "enum": [{{{Quoted(CostKinds)}}}]}, "place": {{{PlaceName("a place to narrow to, as the player said it: its stops and those on or around it; leave it out for every stop")}}}}, "required": ["period", "kind"], "additionalProperties": false}"""),
        new(
            EarningsByPlace,
            "Where the player's closed runs earned most in a period, by the stop where each run's work ended (stop) or by the planet or moon that stop is on or around (body), the largest profit first: each place's name, its runs, profit, hours and pooled rate per hour; then how many places there are (count). With a place, the place found comes first (place, system), and only the stops on or around it, or their bodies, are given.",
            $$$"""{"type": "object", "properties": {"period": {{{Period}}}, "by": {"type": "string", "enum": ["stop", "body"]}, "place": {{{PlaceName("a place to narrow to, as the player said it: its stops and those on or around it; leave it out for every place")}}}}, "required": ["period", "by"], "additionalProperties": false}"""),
        new(
            DayRoute,
            "Where the player has flown today or yesterday, in the player's local time: the legs in the order flown, each with its ship, the stop it left and the stop it reached, and the hydrogen it used as a share of the tank, or why it is left out of the figures; then how many legs there are (count); no time of day.",
            """{"type": "object", "properties": {"day": {"type": "string", "enum": ["today", "yesterday"]}}, "required": ["day"], "additionalProperties": false}"""),
    ];

    /// <summary>
    /// The game's actions as one tool (docs/voice.md "The Game's Actions as Tools"): its one parameter, <c>action</c>,
    /// is an enum of the fixed phrases' actions by the phrase table's names, built from the table, so that the actions
    /// the LLM can reach are the ones the player reads there.
    /// </summary>
    public static ToolDefinition GameActionTool { get; } = new(
        GameAction,
        "Carries out one command the player spoke in their ship, such as putting the landing gear down. Call it once for each command the player asked for, in the order spoken, and only for what they asked.",
        $$$"""{"type": "object", "properties": {"action": {"type": "string", "enum": [{{{string.Join(", ", PhraseTable.Commands.Select(c => $"\"{c.Name}\""))}}}]}}, "required": ["action"], "additionalProperties": false}""");

    /// <summary>
    /// The queries of the player's store of places (docs/voice.md "The Places as Tools"): <c>where_is</c> takes the
    /// one parameter that is text, matched in code against the store alone, and <c>nearest</c> enums of services and kinds.
    /// </summary>
    public static IReadOnlyList<ToolDefinition> Places { get; } =
    [
        new(
            WhereIs,
            "Where a place in the game is, by its name as the player said it: up to three places that match, the closest match first, each with its kind, what it is on or at, its system, its services, and its straight-line distance from where the player is when both are known; also_at instead of a distance when both are on or around the same planet or moon.",
            $$$"""{"type": "object", "properties": {"place": {"type": "string", "minLength": 1, "maxLength": {{{LongestPlace}}}, "description": "the place's name as the player said it"}}, "required": ["place"], "additionalProperties": false}"""),
        new(
            Nearest,
            "The places nearest the player, or nearest a place the player named, of a kind and offering every service given, in that place's system: the place searched around, then up to three other places, the closest first, each with its kind, what it is on or at, and its straight-line distance, or also_at when on or around the same planet or moon. Give services, a kind, or both. Repair, refuel and rearm are vehicle_services.",
            $$$"""{"type": "object", "properties": {"services": {"type": "array", "items": {"type": "string", "enum": [{{{Quoted(Services)}}}]}, "maxItems": {{{MostServices}}}, "uniqueItems": true, "description": "every service a place must offer"}, "kind": {"type": "string", "enum": [{{{Quoted(Kinds)}}}], "description": "the kind of place; leave it out for any"}, "near": {{{PlaceName("a place to search around, as the player said it; leave it out to search around the player")}}}}, "additionalProperties": false}"""),
        new(
            Distance,
            "The straight-line distance between two places the player named: each place found, with its kind, what it is on or at and its system, then the distance between them, or also_at when both are on or around the same planet or moon.",
            $$$"""{"type": "object", "properties": {"from": {{{PlaceName("the first place's name, as the player said it")}}}, "to": {{{PlaceName("the second place's name, as the player said it")}}}}, "required": ["from", "to"], "additionalProperties": false}"""),
        new(
            PlacesAt,
            "What is on or around a place the player named, such as the stations orbiting a planet or the outposts on a moon: the place found, then the places the starmap shows under it, of the kind and with the service given, ordered by kind and then name, each with its kind and what it is on when that is not the place named; at most 10, and more, the count of the rest, and count, how many there are in all.",
            $$$"""{"type": "object", "properties": {"body": {{{PlaceName("the place's name as the player said it")}}}, "kind": {"type": "string", "enum": [{{{Quoted(Kinds)}}}], "description": "the kind of place; leave it out for any"}, "service": {"type": "string", "enum": [{{{Quoted(Services)}}}], "description": "a service each place must offer; leave it out for any"}}, "required": ["body"], "additionalProperties": false}"""),
        new(
            WhereAmI,
            "Where the player is: the place their last quantum jump arrived at, with its kind, what it is on or at, its system, its services and the game's own description of it, and the jurisdiction they last entered, each when known. The game gives both, so it takes no parameter.",
            """{"type": "object", "properties": {}, "additionalProperties": false}"""),
    ];

    /// <summary>The schema of a place's name as the player said it, bounded at <see cref="LongestPlace"/> characters (#169).</summary>
    private static string PlaceName(string description) =>
        $$"""{"type": "string", "minLength": 1, "maxLength": {{LongestPlace}}, "description": "{{description}}"}""";

    /// <summary>The values of an enum, each in quotes, joined for a schema.</summary>
    private static string Quoted(IEnumerable<string> values) => string.Join(", ", values.Select(v => $"\"{v}\""));

    /// <summary>The game's readings now (docs/voice.md "The Game's Readings as Tools"), each taking no parameter.</summary>
    public static IReadOnlyList<ToolDefinition> Readings { get; } =
    [
        new(
            HydrogenAtThisBurn,
            "How long the hydrogen in the ship the player sits in lasts at the current burn, as measured over the last minutes of flight, and the share of the tank it holds now; or why there is no reading.",
            """{"type": "object", "properties": {}, "additionalProperties": false}"""),
    ];

    /// <summary>Every tool, as each request of an exchange lists them: the ledger's queries, the places', the game's readings and its actions.</summary>
    public static IReadOnlyList<ToolDefinition> All { get; } = [.. Ledger, .. Places, .. Readings, GameActionTool];

    /// <summary>The queries, of the ledger, the places and the game's readings: every tool but the game's actions.</summary>
    public static IReadOnlyList<ToolDefinition> Queries { get; } = [.. Ledger, .. Places, .. Readings];

    [GeneratedRegex("^(all|this_month|last_month|[0-9]{4}-(0[1-9]|1[0-2]))$", RegexOptions.CultureInvariant)]
    private static partial Regex PeriodValue();

    /// <summary>A call of one of <see cref="Ledger"/>'s tools, checked against its schema.</summary>
    public static ToolCall Parse(string id, string name, JsonElement input)
    {
        if (input.ValueKind != JsonValueKind.Object)
        {
            return new RefusedCall(id, name, "the input is not an object");
        }

        string[]? parameters = name switch
        {
            Earnings => ["period", "by"],
            RecentRuns => ["count", "activity"],
            RunningCosts => ["period"],
            LedgerStatus => [],
            FuelRoutes => ["ship", "from", "to"],
            UsualFuel => [],
            LastVisit => ["place"],
            CostsByStop => ["period", "kind", "place"],
            EarningsByPlace => ["period", "by", "place"],
            DayRoute => ["day"],
            GameAction => ["action"],
            WhereIs => ["place"],
            Nearest => ["services", "kind", "near"],
            Distance => ["from", "to"],
            PlacesAt => ["body", "kind", "service"],
            WhereAmI => [],
            HydrogenAtThisBurn => [],
            _ => null,
        };
        if (parameters is null)
        {
            return new RefusedCall(id, name, "no such tool");
        }

        if (input.EnumerateObject().Any(p => !parameters.Contains(p.Name, StringComparer.Ordinal)))
        {
            return new RefusedCall(id, name, "a parameter is not the tool's");
        }

        return name switch
        {
            Earnings => ParseEarnings(id, input),
            RecentRuns => ParseRecentRuns(id, input),
            RunningCosts => PeriodOf(input) is { } period ? new RunningCostsCall(id, period) : Refused(id, name),
            FuelRoutes => OptionalPlaceOf(input, "from", out var routeFrom) && OptionalPlaceOf(input, "to", out var routeTo)
                ? String(input, "ship") switch
                {
                    "current" => new FuelRoutesCall(id, CurrentShip: true, routeFrom, routeTo),
                    "all" => new FuelRoutesCall(id, CurrentShip: false, routeFrom, routeTo),
                    _ => Refused(id, name),
                }
                : Refused(id, name),
            UsualFuel => new UsualFuelCall(id),
            HydrogenAtThisBurn => new HydrogenCall(id),
            LastVisit => PlaceOf(input, "place") is { } visited ? new LastVisitCall(id, visited) : Refused(id, name),
            DayRoute => String(input, "day") switch
            {
                "today" => new DayRouteCall(id, Yesterday: false),
                "yesterday" => new DayRouteCall(id, Yesterday: true),
                _ => Refused(id, name),
            },
            EarningsByPlace => PeriodOf(input) is { } placePeriod && String(input, "by") is "stop" or "body" && OptionalPlaceOf(input, "place", out var earnedAt)
                ? new EarningsByPlaceCall(id, placePeriod, String(input, "by") == "body", earnedAt)
                : Refused(id, name),
            CostsByStop => PeriodOf(input) is { } costPeriod && String(input, "kind") is { } costKind && CostKinds.Contains(costKind, StringComparer.Ordinal) && OptionalPlaceOf(input, "place", out var paidAt)
                ? new CostsByStopCall(id, costPeriod, costKind, paidAt)
                : Refused(id, name),
            GameAction => PhraseTable.Commands.FirstOrDefault(c => c.Name == String(input, "action")) is { } phrase
                ? new GameActionCall(id, phrase)
                : new RefusedCall(id, name, "not one of the game's actions"),
            WhereIs => PlaceOf(input, "place") is { } place ? new WhereIsCall(id, place) : Refused(id, name),
            Nearest => ParseNearest(id, input),
            WhereAmI => new WhereAmICall(id),
            PlacesAt => PlaceOf(input, "body") is { } body &&
                OptionalOf(input, "kind", Kinds, out var kind) && OptionalOf(input, "service", Services, out var service)
                ? new PlacesAtCall(id, body, kind, service)
                : Refused(id, name),
            Distance => PlaceOf(input, "from") is { } from && PlaceOf(input, "to") is { } to
                ? new DistanceCall(id, from, to)
                : Refused(id, name),
            _ => new LedgerStatusCall(id),
        };
    }

    private static ToolCall ParseEarnings(string id, JsonElement input)
    {
        var by = String(input, "by") switch
        {
            "activity" => EarningsBy.Activity,
            "ship" => EarningsBy.Ship,
            "faction" => EarningsBy.Faction,
            _ => (EarningsBy?)null,
        };
        return PeriodOf(input) is { } period && by is { } grouped ? new EarningsCall(id, period, grouped) : Refused(id, Earnings);
    }

    private static ToolCall ParseRecentRuns(string id, JsonElement input)
    {
        var activity = String(input, "activity");
        if (!input.TryGetProperty("count", out var countValue) || countValue.ValueKind != JsonValueKind.Number ||
            !countValue.TryGetInt32(out var count) || count is < 1 or > MostRecentRuns ||
            (activity != "any" && !Activities.Contains(activity)))
        {
            return Refused(id, RecentRuns);
        }

        return new RecentRunsCall(id, count, activity == "any" ? null : activity);
    }

    /// <summary>
    /// <c>nearest</c>'s call: 0 to 3 services of the enum, none twice, a kind of the enum or none, at least one of the
    /// two, and a place's name to search around or none.
    /// </summary>
    private static ToolCall ParseNearest(string id, JsonElement input)
    {
        List<string> services = [];
        if (input.TryGetProperty("services", out var given))
        {
            if (given.ValueKind != JsonValueKind.Array || given.GetArrayLength() > MostServices)
            {
                return Refused(id, Nearest);
            }

            foreach (var item in given.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } service ||
                    !Services.Contains(service, StringComparer.Ordinal) || services.Contains(service, StringComparer.Ordinal))
                {
                    return Refused(id, Nearest);
                }

                services.Add(service);
            }
        }

        var kind = String(input, "kind");
        if ((input.TryGetProperty("kind", out _) && (kind is null || !Kinds.Contains(kind, StringComparer.Ordinal))) ||
            (services.Count == 0 && kind is null) ||
            (input.TryGetProperty("near", out _) && PlaceOf(input, "near") is null))
        {
            return Refused(id, Nearest);
        }

        return new NearestCall(id, services, kind, PlaceOf(input, "near"));
    }

    /// <summary>
    /// An optional parameter of an enum: true with <paramref name="value"/> null when it is left out, true with the value
    /// when it is one of <paramref name="allowed"/>, and false otherwise.
    /// </summary>
    private static bool OptionalOf(JsonElement input, string name, IReadOnlyList<string> allowed, out string? value)
    {
        value = String(input, name);
        return input.TryGetProperty(name, out _) ? value is not null && allowed.Contains(value, StringComparer.Ordinal) : value is null;
    }

    private static LedgerPeriod? PeriodOf(JsonElement input) =>
        String(input, "period") is { } value && PeriodValue().IsMatch(value) ? new LedgerPeriod(value) : null;

    /// <summary>
    /// An optional place's name: true with <paramref name="place"/> null when it is left out, true with the name when it
    /// is one <see cref="PlaceOf"/> takes, and false otherwise.
    /// </summary>
    private static bool OptionalPlaceOf(JsonElement input, string name, out string? place)
    {
        place = PlaceOf(input, name);
        return place is not null || !input.TryGetProperty(name, out _);
    }

    /// <summary>A place's name as the player said it: a string of 1 to 64 characters, not only spaces; else null.</summary>
    private static string? PlaceOf(JsonElement input, string name) =>
        String(input, name) is { Length: > 0 and <= LongestPlace } place && !string.IsNullOrWhiteSpace(place) ? place : null;

    private static string? String(JsonElement input, string name) =>
        input.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;


    private static RefusedCall Refused(string id, string name) => new(id, name, "a value is missing or not allowed");
}
