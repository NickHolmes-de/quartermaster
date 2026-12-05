using System.Text.Json;
using Quartermaster.Text;
using Quartermaster.Voice.Phrases;

namespace Quartermaster.Voice.Llm;

/// <summary>A tool as the request names it: its name, what it is for, and its input's schema as JSON.</summary>
public sealed record ToolDefinition(string Name, string Description, string InputSchema);

/// <summary>What every call has: the id of the LLM's tool use, and the tool's name.</summary>
public abstract record CheckedCall(string Id, string Name);

internal sealed record HydrogenCall(string Id) : CheckedCall(Id, LlmTools.HydrogenAtThisBurn);

internal sealed record PlayerStatusCall(string Id) : CheckedCall(Id, LlmTools.PlayerStatus);

internal sealed record ShipStatusCall(string Id) : CheckedCall(Id, LlmTools.ShipStatus);

/// <param name="Place">The name as the player said it, at most 64 characters, matched against the store of places alone (#169).</param>
internal sealed record WhereIsCall(string Id, string Place) : CheckedCall(Id, LlmTools.WhereIs);

/// <param name="Services">0 to 3 of <see cref="LlmTools.Services"/>, each a place must offer, none twice.</param>
/// <param name="Kind">One of <see cref="LlmTools.Kinds"/>, or null for any; given when no service is.</param>
/// <param name="Near">A place's name to search around, as the player said it; null for where the player is.</param>
internal sealed record NearestCall(string Id, IReadOnlyList<string> Services, string? Kind, string? Near = null) : CheckedCall(Id, LlmTools.Nearest);

/// <param name="From">The first place's name, as the player said it; null for where the player is (#323).</param>
/// <param name="To">The second place's name, as the player said it.</param>
internal sealed record DistanceCall(string Id, string? From, string To) : CheckedCall(Id, LlmTools.Distance);

/// <param name="Body">The place's name, as the player said it.</param>
/// <param name="Kind">One of <see cref="LlmTools.Kinds"/>, or null for any.</param>
/// <param name="Service">One of <see cref="LlmTools.Services"/>, or null for any.</param>
internal sealed record PlacesAtCall(string Id, string Body, string? Kind, string? Service) : CheckedCall(Id, LlmTools.PlacesAt);

internal sealed record WhereAmICall(string Id) : CheckedCall(Id, LlmTools.WhereAmI);

/// <param name="Sql">The LLM's SQL, at most <see cref="StoreQueryTool.MostSqlCharacters"/> characters, run on the guarded connection alone (ADR 0025).</param>
internal sealed record SqlQueryCall(string Id, string Sql) : CheckedCall(Id, LlmTools.Query);

/// <summary>A game action the LLM chose, found among the phrase table's actions (GAME-11).</summary>
internal sealed record GameActionCall(string Id, FixedPhrase Phrase) : CheckedCall(Id, LlmTools.GameAction);

/// <summary>A call the code refused, so that no query runs: its reason is from a fixed set in the code.</summary>
internal sealed record RefusedCall(string Id, string Name, string Reason) : CheckedCall(Id, Name);

/// <summary>A query's call, of the store, the places or the game's readings: a case of its own for each tool.</summary>
internal union QueryCall(
    HydrogenCall,
    PlayerStatusCall,
    ShipStatusCall,
    WhereIsCall,
    NearestCall,
    DistanceCall,
    PlacesAtCall,
    WhereAmICall,
    SqlQueryCall)
{
    /// <summary>The call as every case has it, its id and its tool's name.</summary>
    public CheckedCall Checked => this switch
    {
        HydrogenCall c => c,
        PlayerStatusCall c => c,
        ShipStatusCall c => c,
        WhereIsCall c => c,
        NearestCall c => c,
        DistanceCall c => c,
        PlacesAtCall c => c,
        WhereAmICall c => c,
        SqlQueryCall c => c,
    };
}

/// <summary>
/// A call of a tool, its input checked by the code: a query, the game's action, or one the code refused, so that a
/// tool added to the tools is a compile error until it has a case.
/// </summary>
public union ToolCall(QueryCall, GameActionCall, RefusedCall)
{
    /// <summary>The call as every case has it, its id and its tool's name.</summary>
    public CheckedCall Checked => this switch
    {
        QueryCall query => query.Checked,
        GameActionCall action => action,
        RefusedCall refused => refused,
    };

    /// <summary>Whether the call asks for the game's action, chosen or refused, rather than a query.</summary>
    public bool IsAction => this switch
    {
        QueryCall => false,
        GameActionCall => true,
        RefusedCall refused => refused.Name == LlmTools.GameAction,
    };
}

/// <summary>
/// The LLM's tools (docs/voice.md "The LLM"): <c>query</c>, the one tool that reads the ledger (ADR 0035), the place
/// tools, the game's readings and the game's actions. No parameter but <c>query</c>'s SQL is free text: each is an enum,
/// written as the tool's schema and checked here before a query runs, or a place's name, at most 64 characters, matched
/// against the store of places alone (#169). A call that fails a check is refused with its reason, and runs no query.
/// </summary>
public static class LlmTools
{
    public const string GameAction = "game_action";
    public const string WhereIs = "where_is";
    public const string Nearest = "nearest";
    public const string Distance = "distance";
    public const string PlacesAt = "places_at";
    public const string WhereAmI = "where_am_i";
    public const string HydrogenAtThisBurn = "hydrogen_at_this_burn";
    public const string PlayerStatus = "player_status";
    public const string ShipStatus = "ship_status";
    public const string Query = "query";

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

    /// <summary>The activities, as the ledger names them; a test checks them against the ledger's <c>Activities.All</c>.</summary>
    public static IReadOnlyList<string> Activities { get; } = ["contract", "trade", "mining", "salvage"];

    /// <summary>What feeds a place's name besides the player's words: the names another call returned (#199).</summary>
    private const string PlaceSources = "the place's name as the player said it, or a stop or body name that query returned";

    /// <summary>
    /// The game's actions as one tool (docs/voice.md "The Game's Actions as Tools"): its one parameter, <c>action</c>,
    /// is an enum of the fixed phrases' actions by the phrase table's names, built from the table, so that the actions
    /// the LLM can reach are the ones the player reads there.
    /// </summary>
    public static ToolDefinition GameActionTool { get; } = new(
        GameAction,
        "Call when the player asks for something to be done in their ship, such as putting the landing gear down: once for each command they asked for, in the order spoken, and only for what they asked. Chaff is noise: deploy_noise. Decoys are flares: launch_decoys. all_countermeasures fires decoys and noise together, only when the player asks for all countermeasures; flares and chaff asked for together are launch_decoys and deploy_noise. Gear in or up is retract_landing_gear. Asking the tower for a pad is request_landing. Blowing the ship up is self_destruct.",
        $$$"""{"type": "object", "properties": {"action": {"type": "string", "enum": [{{{string.Join(", ", PhraseTable.Commands.Select(c => $"\"{c.Name}\""))}}}], "description": "the command the player asked for"}}, "required": ["action"], "additionalProperties": false}""");

    /// <summary>
    /// The queries of the player's store of places (docs/voice.md "The Places as Tools"): each place's name is text,
    /// matched in code against the store alone, and <c>nearest</c> takes enums of services and kinds.
    /// </summary>
    public static IReadOnlyList<ToolDefinition> Places { get; } =
    [
        new(
            WhereIs,
            "Call for where a place is or what it is like, and for how far a place is from the player: it gives the distance from where the player is, so that needs no distance call. Returns up to three places that match, the closest match first, each with its kind, what it is on or at, its system, its services, and its straight-line distance from where the player is when both are known; also_at instead of a distance when both are on or around the same planet or moon. The first may have the game's own description.",
            $$$"""{"type": "object", "properties": {"place": {{{PlaceName(PlaceSources)}}}}, "required": ["place"], "additionalProperties": false}"""),
        new(
            Nearest,
            "Call for where to get something done or bought, or for the nearest place of a kind, with every service asked for, the kind, or both, and with near when the player names the place to search around. Repair, refuel and rearm are vehicle_services. Returns the place searched around, then up to three other places in its system of that kind offering every service, the closest first, each with its kind, what it is on or at, and its straight-line distance, or also_at when on or around the same planet or moon.",
            $$$"""{"type": "object", "properties": {"services": {"type": "array", "items": {"type": "string", "enum": [{{{Quoted(Services)}}}]}, "maxItems": {{{MostServices}}}, "uniqueItems": true, "description": "every service a place must offer"}, "kind": {"type": "string", "enum": [{{{Quoted(Kinds)}}}], "description": "the kind of place; leave it out for any"}, "near": {{{PlaceName("a place to search around: " + PlaceSources + "; leave it out to search around the player")}}}}, "additionalProperties": false}"""),
        new(
            Distance,
            "Call for how far one place is from another, or from the player, such as how far is it from here: leave from out for where the player is, which the game gives. Returns each place found, the player's place as from_place when from is left out, with its kind, what it is on or at and its system, then the straight-line distance between them, or also_at when both are on or around the same planet or moon.",
            $$$"""{"type": "object", "properties": {"from": {{{PlaceName("the first place: " + PlaceSources + "; leave it out for where the player is")}}}, "to": {{{PlaceName("the second place: " + PlaceSources)}}}}, "required": ["to"], "additionalProperties": false}"""),
        new(
            PlacesAt,
            "Call for what is on or around a place, such as the stations orbiting a planet or the outposts on a moon, with the kind and the service when the player names them. When it gives more, say that more were left out and offer to narrow by kind or service. Returns the place found, then the places the starmap shows under it, of the kind and with the service given, ordered by kind and then name, each with its kind and what it is on when that is not the place named; at most 10, and more, the count of the rest, and count, how many there are in all.",
            $$$"""{"type": "object", "properties": {"body": {{{PlaceName(PlaceSources)}}}, "kind": {"type": "string", "enum": [{{{Quoted(Kinds)}}}], "description": "the kind of place; leave it out for any"}, "service": {"type": "string", "enum": [{{{Quoted(Services)}}}], "description": "a service each place must offer; leave it out for any"}}, "required": ["body"], "additionalProperties": false}"""),
        new(
            WhereAmI,
            "Call for where the player is, and say the place as where their last quantum jump arrived. The game gives both, so it takes no parameter. Returns that place, with its kind, what it is on or at, its system, its services and the game's own description of it, and the jurisdiction the player last entered, each when known.",
            """{"type": "object", "properties": {}, "additionalProperties": false}"""),
    ];

    /// <summary>The schema of a place's name as the player said it, bounded at <see cref="GameText.LongestName"/> characters (#169).</summary>
    private static string PlaceName(string description) =>
        $$"""{"type": "string", "minLength": 1, "maxLength": {{GameText.LongestName}}, "description": "{{description}}"}""";

    /// <summary>The values of an enum, each in quotes, joined for a schema.</summary>
    private static string Quoted(IEnumerable<string> values) => string.Join(", ", values.Select(v => $"\"{v}\""));

    /// <summary>The game's readings now (docs/voice.md "The Game's Readings as Tools"), each taking no parameter.</summary>
    public static IReadOnlyList<ToolDefinition> Readings { get; } =
    [
        new(
            HydrogenAtThisBurn,
            "Call for how long the player can fly at this burn. With the note no reading at this burn, say the burn is too slow to measure yet, not that the fuel is fine. Returns how long the hydrogen in the ship the player sits in lasts at the current burn, as measured over the last minutes of flight, and the share of the tank it holds now; or why there is no reading.",
            """{"type": "object", "properties": {}, "additionalProperties": false}"""),
        new(
            PlayerStatus,
            "Call for how the player's character is doing, such as how am I doing or can I breathe out there: their health, oxygen, food, drink, body temperature, heart rate, whether the air where they are is breathable, the temperature outside, and their crime stat. For a status report, such as how are we doing, call ship_status in the same response too. The game gives them, so it takes no parameter. Returns each field with its figure and its band: food and drink are how fed and watered the character is. Say a field whose band is unknown as not known, never as fine; say a field with no band as its figure, never as high, low or fine. Or the note no stream, when nothing can be read now.",
            """{"type": "object", "properties": {}, "additionalProperties": false}"""),
        new(
            ShipStatus,
            "Call for how the ship the player sits in is doing, such as how's my ship or are any warnings lit: its power, shields' power, landing gear, VTOL, whether it has landed, the warning lights lit, its hydrogen and quantum fuel, decoys and noise, hull and shields. For how long the fuel lasts, call hydrogen_at_this_burn; for a status report, such as how are we doing, call player_status in the same response too. The game gives them, so it takes no parameter. Returns the ship, each field with its state or figure, and the lights lit with their level and count. Say a field whose band is unknown as not known, never as fine, and a count of unknown as the lights not read, never as none lit; say a field with no band as its figure, never as high, low or fine. Or a note: no stream, when nothing can be read now, or no ship seated.",
            """{"type": "object", "properties": {}, "additionalProperties": false}"""),
    ];

    /// <summary>
    /// The <c>query</c> tool (ADR 0025 to 0027), the one tool that reads the ledger (ADR 0035): one SQL <c>SELECT</c>
    /// over the views of <see cref="QueryViews"/>, with each view's columns and the questions it answers, the functions,
    /// the measures and the least counts, and the fixed notes of <c>trip_fuel</c>, kept as short as it can be,
    /// since it is on the cached prefix (docs/voice.md "The Store's Query"). <c>measure-llm --withhold reads</c> offers it
    /// with <see cref="GameActionTool"/> alone, as each request will once the place tools and the readings leave too.
    /// </summary>
    public static ToolDefinition QueryTool { get; } = new(
        Query,
        "Call for anything about the player's books, legs, ship, character or the charts. Write one SQLite SELECT over these views; several queries may go in one response. " +
        "runs(run, activity, ship, faction, day, month, stop, body, profit_auec, hours, running_costs_auec, rate_per_hour): each closed run; activity is " + string.Join(", ", Activities) + "; profit is already net of the running costs counted against it; stop and body are where its work ended; the highest run is the latest. " +
        "legs(leg, ship, from_stop, from_body, to_stop, to_body, day, month, hydrogen_share, quantum_share, spoiled, version): the fuel each leg used; spoiled is the reason a leg is left out of the fuel figures, so keep the others with spoiled IS NULL; the highest leg is the latest; for the fuel of several legs, say each leg's share by its stops, never a sum. " +
        "stops(leg, stop, body, ship, day, month): each arrival, a visit. " +
        "running_costs(ship, stop, body, kind, amount_auec, day, month, against_run): each payment, kind fuel, repair, ammunition or unknown, against_run yes or no; the player's own past payments, never today's prices; an unknown kind may leave a kind's figure short. " +
        "ship_months(ship, month, run_count, profit_auec, running_costs_auec, running_costs_outside_runs_auec, profit_after_running_costs_auec, flown_hours): each ship's month; profit_after_running_costs_auec takes off the costs outside runs too. " +
        "routes(ship, from_stop, to_stop, leg_count, spoiled_count, usual_hydrogen_share, low_hydrogen_share, high_hydrogen_share): each route one way, for the fuel between two stops the player names; usual is the median, low and high the quartiles, null with too few legs: then read legs and say each leg's share. " +
        "trip_fuel(ship, from_stop, to_stop, reason, hydrogen_leg_count, usual_hydrogen_share, most_hydrogen_share, hydrogen_in_tank_share, left_after_usual_hydrogen_share, left_after_most_hydrogen_share, and the same for quantum): one row, only the jump to the quantum target set now, for will I make it and how much this jump takes, never a route the player names; usual is null with too few legs, and reason says why: then say each leg's share; left below 0% means the tank runs dry. " +
        "open_runs(activity, faction, started, costs_auec, age_days): the runs still open. books(open_run_count, open_costs_auec, kept_apart_spent_auec, kept_apart_income_auec, unlabelled_count): what the figures leave out. " +
        "places(place, kind, on_place, body, system, description, service): the charts, one row for each service, so count DISTINCT place; kind is " + string.Join(", ", Kinds) + ", so a station is kind = 'station'; service is " + string.Join(", ", Services) + "; repair, refuel and rearm are vehicle_services; description is the charts' own words, for tell me about a place. " +
        "now(place, body, system, ship, hydrogen_share, quantum_share, target, landed, jurisdiction): one row, where the player is and the jurisdiction last entered. " +
        "player_now(health_share, health_band, oxygen_share, oxygen_band, food_share, food_band, drink_share, drink_band, body_temperature, body_temperature_band, heart_rate, heart_rate_band, breathable, outside_temperature, crime_stat): one row, for how the player is doing, food and drink being how fed and watered. " +
        "ship_now(ship, power, shield_power, gear, vtol, landed, hydrogen_share, quantum_share, hydrogen_lasts, decoys, noise, hull_share, hull_band, shields_share, shields_band, warning_count, warning_band) and warnings_now(light, level): the ship the player sits in and each light lit; hydrogen_lasts is how long it lasts at this burn; warning_band unknown means a light was not read. " +
        "A band unknown is not known, never fine; a figure with no band is said as itself. No row: nothing can be read now. " +
        "place_named('Miler''s Rest') gives the charts' name of the place said, even misspelt; distance_km(a, b) the straight-line km between two places, so say about; the nearest is SELECT DISTINCT place, distance_km(place, (SELECT place FROM now)) AS distance_km FROM places WHERE … AND distance_km > 0 ORDER BY distance_km, which leaves out where the player is and a place with no distance; two places on one body are both there, with no distance. " +
        "day is YYYY-MM-DD and month YYYY-MM, local; today is in the first message. Match a name with LIKE and %. For the latest row, ORDER BY DESC LIMIT 1: a computed column holds only a figure, or place_named's name. " +
        "Name each computed column with its unit's ending: _auec, _per_hour, _hours, _share, _count, _days or _km. A rate over several runs is pooled_rate(profit_auec, hours), never avg(rate_per_hour); a usual figure is median(x), a quartile percentile_cont(x, 0.25), never where a view's is null; percentile_cont is null with too few rows: then say each row. Never say how many rows a figure needs, but as reason gives it. " +
        "At most 20 rows come back, with count. " +
        "Example: SELECT faction, pooled_rate(profit_auec, hours) AS rate_per_hour FROM runs WHERE ship LIKE '%Cutlass%' GROUP BY faction ORDER BY rate_per_hour DESC.",
        """{"type": "object", "properties": {"sql": {"type": "string", "minLength": 1, "maxLength": 2048, "description": "one SQLite SELECT over the views"}}, "required": ["sql"], "additionalProperties": false}""");

    /// <summary>
    /// Every tool, as each request of an exchange lists them: the places', the game's readings, <c>query</c> and the
    /// game's actions.
    /// </summary>
    public static IReadOnlyList<ToolDefinition> All { get; } = [.. Places, .. Readings, QueryTool, GameActionTool];

    /// <summary>The queries, of the places, the game's readings and the store: every tool but the game's actions.</summary>
    public static IReadOnlyList<ToolDefinition> Queries { get; } = [.. Places, .. Readings, QueryTool];

    /// <summary>A call of one of <see cref="All"/>'s tools, checked against its schema.</summary>
    public static ToolCall Parse(string id, string name, JsonElement input)
    {
        if (input.ValueKind != JsonValueKind.Object)
        {
            return new RefusedCall(id, name, "the input is not an object");
        }

        string[]? parameters = name switch
        {
            GameAction => ["action"],
            WhereIs => ["place"],
            Nearest => ["services", "kind", "near"],
            Distance => ["from", "to"],
            PlacesAt => ["body", "kind", "service"],
            WhereAmI => [],
            HydrogenAtThisBurn => [],
            PlayerStatus => [],
            ShipStatus => [],
            Query => ["sql"],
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

        if (name == GameAction)
        {
            return PhraseTable.Commands.FirstOrDefault(c => c.Name == String(input, "action")) is { } phrase
                ? new GameActionCall(id, phrase)
                : new RefusedCall(id, name, "not one of the game's actions");
        }

        return ParseQuery(id, name, input) is { } query ? query : Refused(id, name);
    }

    /// <summary>
    /// A query's call, by its tool's name, each named, so that no tool runs another's query; null when its input fails
    /// a check, or the name is no query's.
    /// </summary>
    private static QueryCall? ParseQuery(string id, string name, JsonElement input) => name switch
    {
        HydrogenAtThisBurn => new HydrogenCall(id),
        PlayerStatus => new PlayerStatusCall(id),
        ShipStatus => new ShipStatusCall(id),
        WhereIs => PlaceOf(input, "place") is { } place ? new WhereIsCall(id, place) : NoQuery,
        Nearest => ParseNearest(id, input),
        WhereAmI => new WhereAmICall(id),
        PlacesAt => PlaceOf(input, "body") is { } body &&
            OptionalOf(input, "kind", Kinds, out var kind) && OptionalOf(input, "service", Services, out var service)
            ? new PlacesAtCall(id, body, kind, service)
            : NoQuery,
        Distance => OptionalPlaceOf(input, "from", out var from) && PlaceOf(input, "to") is { } to
            ? new DistanceCall(id, from, to)
            : NoQuery,
        Query => String(input, "sql") is { Length: > 0 and <= StoreQueryTool.MostSqlCharacters } sql
            ? new SqlQueryCall(id, sql)
            : NoQuery,

        // A name no query has, which the table of parameters has refused already.
        _ => NoQuery,
    };

    /// <summary>No query: its input failed a check.</summary>
    private static QueryCall? NoQuery => null;

    /// <summary>
    /// <c>nearest</c>'s call: 0 to 3 services of the enum, none twice, a kind of the enum or none, at least one of the
    /// two, and a place's name to search around or none.
    /// </summary>
    private static QueryCall? ParseNearest(string id, JsonElement input)
    {
        List<string> services = [];
        if (input.TryGetProperty("services", out var given))
        {
            if (given.ValueKind != JsonValueKind.Array || given.GetArrayLength() > MostServices)
            {
                return NoQuery;
            }

            foreach (var item in given.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } service ||
                    !Services.Contains(service, StringComparer.Ordinal) || services.Contains(service, StringComparer.Ordinal))
                {
                    return NoQuery;
                }

                services.Add(service);
            }
        }

        var kind = String(input, "kind");
        if ((input.TryGetProperty("kind", out _) && (kind is null || !Kinds.Contains(kind, StringComparer.Ordinal))) ||
            (services.Count == 0 && kind is null) ||
            (input.TryGetProperty("near", out _) && PlaceOf(input, "near") is null))
        {
            return NoQuery;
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
        String(input, name) is { Length: > 0 and <= GameText.LongestName } place && !string.IsNullOrWhiteSpace(place) ? place : null;

    private static string? String(JsonElement input, string name) =>
        input.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static RefusedCall Refused(string id, string name) => new(id, name, "a value is missing or not allowed");
}
