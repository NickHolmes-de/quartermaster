using Quartermaster.Voice.Llm;

namespace Quartermaster.ConsoleCommands;

/// <summary>
/// The spike of ADR 0035 (#416), for <c>measure-llm --withhold reads</c>: the <c>query</c> tool as the only read tool,
/// its description kept as short as it can be. Every view and function it reads is the app's own (<see cref="QueryViews"/>,
/// <see cref="App.PlaceFunctions"/>) over the made-up store (<see cref="MadeUpStore"/>), so that nothing of the spike's is
/// left but this description.
/// </summary>
internal static class ReadsSpike
{
    /// <summary>
    /// <c>query</c> as the spike offers it, the only tool that reads: every view the app has and the spike's, and the
    /// places' functions, in a description kept as short as it can be.
    /// </summary>
    public static ToolDefinition QueryTool { get; } = new(
        LlmTools.Query,
        "Call for anything about the player's books, legs, ship, character or the charts. Write one SQLite SELECT over these views; several queries may go in one response. " +
        "runs(run, activity, ship, faction, day, month, stop, body, profit_auec, hours, running_costs_auec, rate_per_hour): each closed run; activity is " + string.Join(", ", LlmTools.Activities) + "; profit is already net of the running costs counted against it; stop and body are where its work ended; the highest run is the latest. " +
        "legs(leg, ship, from_stop, from_body, to_stop, to_body, day, month, hydrogen_share, quantum_share, spoiled, version): the fuel each leg used; spoiled is the reason a leg is left out of the fuel figures, so keep the others with spoiled IS NULL; the highest leg is the latest. " +
        "stops(leg, stop, body, ship, day, month): each arrival, a visit. " +
        "running_costs(ship, stop, body, kind, amount_auec, day, month, against_run): each payment, kind fuel, repair, ammunition or unknown, against_run yes or no; the player's own past payments, never today's prices; an unknown kind may leave a kind's figure short. " +
        "ship_months(ship, month, run_count, profit_auec, running_costs_auec, running_costs_outside_runs_auec, profit_after_running_costs_auec, flown_hours): each ship's month; profit_after_running_costs_auec takes off the costs outside runs too. " +
        "routes(ship, from_stop, to_stop, leg_count, spoiled_count, usual_hydrogen_share, low_hydrogen_share, high_hydrogen_share): each route one way; usual is the median, low to high the middle half of the legs, given only over four legs or more: with fewer, give each leg from legs. " +
        "trip_fuel(ship, from_stop, to_stop, reason, hydrogen_leg_count, usual_hydrogen_share, most_hydrogen_share, hydrogen_in_tank_share, left_after_usual_hydrogen_share, left_after_most_hydrogen_share, and the same for quantum): one row, for whether the fuel lasts to the quantum target and how much this jump takes; usual is given only over three legs or more, else reason says why; left below 0% means the tank runs dry. " +
        "open_runs(activity, faction, started, costs_auec, age_days): the runs still open. books(open_run_count, open_costs_auec, kept_apart_spent_auec, kept_apart_income_auec, unlabelled_count): what the figures leave out. " +
        "places(place, kind, on_place, body, system, service): the charts, one row for each service, so count DISTINCT place; kind is " + string.Join(", ", LlmTools.Kinds) + "; service is " + string.Join(", ", LlmTools.Services) + "; repair, refuel and rearm are vehicle_services. " +
        "now(place, body, system, ship, hydrogen_share, quantum_share, target, landed): where the player is. " +
        "player_now(health_share, health_band, oxygen_share, oxygen_band, food_share, food_band, drink_share, drink_band, body_temperature, body_temperature_band, heart_rate, heart_rate_band, breathable, outside_temperature, crime_stat): the character, food and drink being how fed and watered. " +
        "ship_now(ship, power, shield_power, gear, vtol, landed, hydrogen_share, quantum_share, hydrogen_lasts, decoys, noise, hull_share, hull_band, shields_share, shields_band, warning_count) and warnings_now(light, level): the ship the player sits in; hydrogen_lasts is how long it lasts at this burn. " +
        "A band unknown is not known, never fine; a figure with no band is said as itself. No row: nothing can be read now. " +
        "place_named('Miler''s Rest') gives the charts' name of the place said; distance_km(a, b) the straight-line km between two places, so say about; the nearest is ORDER BY distance_km(place, (SELECT place FROM now)); two places on one body are both there, with no distance. " +
        "day is YYYY-MM-DD and month YYYY-MM, local; today is in the first message. Match a name with LIKE and %. For the latest row, ORDER BY DESC LIMIT 1: a computed column holds only a figure. " +
        "Name each computed column with its unit's ending: _auec, _per_hour, _hours, _share, _count, _days or _km. A rate over several runs is pooled_rate(profit_auec, hours), never avg(rate_per_hour); a usual figure is median(x). " +
        "At most 20 rows come back, with count. " +
        "Example: SELECT faction, pooled_rate(profit_auec, hours) AS rate_per_hour FROM runs WHERE ship LIKE '%Cutlass%' GROUP BY faction ORDER BY rate_per_hour DESC.",
        """{"type": "object", "properties": {"sql": {"type": "string", "minLength": 1, "maxLength": 2048, "description": "one SQLite SELECT over the views"}}, "required": ["sql"], "additionalProperties": false}""");
}
