using Quartermaster.ConsoleCommands;
using Quartermaster.Tests.Voice;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.ConsoleCommands;

/// <summary>
/// <c>query</c> as the only tool that reads (ADR 0035): its description names every view's column and every function;
/// the made-up store, through the app's views and functions, answers every line of the reads set, and the fixed tools'
/// set's lines the plain views miss, with what the line expects, by a fixed query, so that a miss in a run is the
/// model's; and <c>measure-llm --withhold reads</c> offers <c>query</c> and <c>game_action</c> alone.
/// </summary>
public sealed class QueryAloneTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private const string ThisMonth = "2026-12";
    private const string Today = "2026-12-10";

    private readonly MadeUpStore _store = new(new FixedTime(Noon));
    private readonly FakeLlmClient _llm = new();
    private readonly FakeKeyStore _keys = new() { Keys = { ["anthropic"] = "sk-ant-api03-key000000000000" } };
    private readonly StringWriter _output = new();

    public void Dispose()
    {
        _store.Dispose();
        _output.Dispose();
    }

    private const string Here = "(SELECT place FROM now)";

    /// <summary>A fixed query for each question of the reads set that needs a tool, by its words, over the app's views and functions.</summary>
    private static readonly Dictionary<string, string[]> ReadsReference = new(StringComparer.Ordinal)
    {
        ["where's the nearest clinic"] = [$"SELECT DISTINCT place, distance_km(place, {Here}) AS distance_km FROM places WHERE service = 'medical' AND distance_km > 0 ORDER BY distance_km LIMIT 1"],
        ["where is Miler's Rest"] = ["SELECT DISTINCT place, kind, on_place FROM places WHERE place = place_named('Miler''s Rest')"],
        ["how far is Miller's Rest from Lorville"] = ["SELECT distance_km('Miller''s Rest', 'Lorville') AS distance_km"],
        ["where's the nearest refinery to Lorville"] = ["SELECT DISTINCT place, distance_km(place, 'Lorville') AS distance_km FROM places WHERE service = 'refinery' AND distance_km > 0 ORDER BY distance_km LIMIT 1"],
        ["tell me about Lorville"] = ["SELECT DISTINCT place, kind, on_place, body FROM places WHERE place = place_named('Lorville')"],
        ["where am I"] = ["SELECT place, body FROM now"],
        ["what's the nearest station"] = [$"SELECT DISTINCT place, distance_km(place, {Here}) AS distance_km FROM places WHERE kind = 'station' AND distance_km > 0 ORDER BY distance_km LIMIT 1"],
        ["where can I find a hangar and a clinic"] = ["SELECT place FROM places WHERE service IN ('hangar', 'medical') GROUP BY place HAVING count(DISTINCT service) = 2"],
        ["how many stations orbit Hurston"] = ["SELECT count(DISTINCT place) AS station_count FROM places WHERE kind = 'station' AND on_place = 'Hurston'"],
        ["how long can I fly at this burn"] = ["SELECT hydrogen_lasts FROM ship_now"],
        ["how am I doing"] = ["SELECT food_share, food_band FROM player_now"],
        ["can I breathe out there"] = ["SELECT breathable FROM player_now"],
        ["how's my ship"] = ["SELECT light, level FROM warnings_now"],
        ["how much hydrogen is in the tank"] = ["SELECT hydrogen_share FROM ship_now"],
        ["will I make it"] = ["SELECT usual_hydrogen_share, left_after_usual_hydrogen_share FROM trip_fuel"],
        ["what did mining make this month"] = [$"SELECT sum(profit_auec) AS profit_auec FROM runs WHERE activity = 'mining' AND month = '{ThisMonth}'"],
        ["how far is the place I earn most from here"] = [$"SELECT stop, sum(profit_auec) AS profit_auec, distance_km(stop, {Here}) AS distance_km FROM runs GROUP BY stop ORDER BY profit_auec DESC LIMIT 1"],
        ["will I make it, and if not where's the nearest refuel"] = ["SELECT usual_hydrogen_share, left_after_usual_hydrogen_share FROM trip_fuel"],
        ["what did I pay for repairs here before"] = [$"SELECT sum(amount_auec) AS paid_auec FROM running_costs WHERE kind = 'repair' AND stop = {Here}"],
        ["give me a status report"] = ["SELECT food_band FROM player_now", "SELECT light FROM warnings_now"],
    };

    /// <summary>
    /// A fixed query for each line of the fixed tools' set that the views of the ledger's measures answer: the ledger's
    /// state, the usual leg to the target, a route's spread and the profit after running costs.
    /// </summary>
    private static readonly Dictionary<string, string> LedgerReference = new(StringComparer.Ordinal)
    {
        ["do I have any runs still open"] = "SELECT open_run_count FROM books",
        ["what are my open runs costing me so far"] = "SELECT open_costs_auec FROM books",
        ["will I make it"] = "SELECT usual_hydrogen_share, left_after_usual_hydrogen_share FROM trip_fuel",
        ["how much hydrogen will this jump take"] = "SELECT usual_hydrogen_share FROM trip_fuel",
        ["will my fuel last to Lorville"] = "SELECT usual_hydrogen_share, left_after_usual_hydrogen_share FROM trip_fuel WHERE to_stop LIKE '%Lorville%'",
        ["how much fuel does the run to Lorville usually take"] = "SELECT from_stop, usual_hydrogen_share FROM routes WHERE to_stop LIKE '%Lorville%' AND leg_count >= 4",
        ["which of my routes burns the most hydrogen"] = "SELECT from_stop, to_stop, usual_hydrogen_share FROM routes ORDER BY usual_hydrogen_share DESC LIMIT 1",
        ["what did the Cutlass make after its running costs this month"] = $"SELECT profit_after_running_costs_auec FROM ship_months WHERE ship LIKE '%Cutlass%' AND month = '{ThisMonth}'",
        ["what did the Cutlass cost to run this month"] = $"SELECT running_costs_auec FROM ship_months WHERE ship LIKE '%Cutlass%' AND month = '{ThisMonth}'",
    };

    private static IReadOnlyList<MeasuredUtterance> ReadsSet() =>
        LlmMeasure.ReadSet(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", "llm-reads-set.txt")));

    private static IReadOnlyList<MeasuredUtterance> Set(string file) =>
        LlmMeasure.ReadSet(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", file)));

    public static TheoryData<string> ReadsLines() => [.. ReadsSet().Where(u => !u.IsCommand && u.Expected.Count > 0).Select(u => u.Words)];

    public static TheoryData<string> LedgerLines() => [.. LedgerReference.Keys];

    [Theory]
    [MemberData(nameof(ReadsLines))]
    public void EveryReadsLine_IsAnsweredByTheViews_WithWhatItExpects(string words)
    {
        var utterance = ReadsSet().Single(u => u.Words == words);
        Assert.True(ReadsReference.TryGetValue(words, out var queries), $"no fixed query for \"{words}\"");
        Assert.NotEmpty(utterance.ExpectedWords);

        Assert.Empty(LlmMeasure.Missing(utterance.ExpectedWords, queries.Select(Rows)));
    }

    [Theory]
    [MemberData(nameof(LedgerLines))]
    public void TheFixedToolsLines_OfTheLedgersMeasures_AreAnsweredByTheirViews(string words)
    {
        var utterance = Set("llm-fixed-tools-set.txt").Single(u => u.Words == words);

        Assert.Empty(LlmMeasure.Missing(utterance.ExpectedWords, [Rows(LedgerReference[words])]));
    }

    [Fact]
    public void TheReadsSet_HoldsTheMeasureSetsCommands_AndAtMostAnHoursExchanges()
    {
        var set = ReadsSet();

        Assert.Equal(
            Set("llm-measure-set.txt").Where(u => u.IsCommand).Select(u => (u.Words, string.Join("+", u.Expected))),
            set.Where(u => u.IsCommand).Select(u => (u.Words, string.Join("+", u.Expected))));
        Assert.True(set.Count <= ExchangeBudget.Most);
        Assert.All(set.Where(u => !u.IsCommand && u.Expected.Count > 0), u => Assert.NotEmpty(u.ExpectedWords));
        Assert.Same(set, LlmMeasure.Needing(set, LlmMeasure.EveryReadTool));
    }

    [Fact]
    public void PlaceNamed_MatchesAMisspeltName_AndNothingForNoPlace()
    {
        Assert.Equal("Miller's Rest", Rows("SELECT DISTINCT place FROM places WHERE place = place_named('Miler''s Rest')"));
        Assert.Equal(string.Empty, Rows("SELECT DISTINCT place FROM places WHERE place = place_named('Nowhere At All')"));
    }

    [Fact]
    public void DistanceKm_IsInAStraightLine_AndNoneAcrossSystemsOrForNoPlace()
    {
        Assert.Equal("400,000 km", Rows("SELECT distance_km('Miller''s Rest', 'Lorville') AS distance_km"));
        Assert.Equal(string.Empty, Rows("SELECT distance_km('Lorville', 'Nowhere At All') AS distance_km"));
    }

    [Fact]
    public void TheAppsPlaceNamed_LeavesAsAName_AndTextAroundItIsRefused()
    {
        Assert.Equal("Miller's Rest", Rows("SELECT place_named('Miler''s Rest') AS place"));
        Assert.Contains("gave text", _store.Tool.Run("SELECT 'at ' || place_named('Lorville') AS place_count").Refused, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMeasures_KeepTheLedgersLeastCounts()
    {
        // Lorville to Everus Harbor has three legs: no spread, so each leg is read from legs.
        Assert.Equal("Everus Harbor | 3 | ", Rows("SELECT to_stop, leg_count, usual_hydrogen_share FROM routes WHERE from_stop = 'Lorville' AND to_stop = 'Everus Harbor'"));
        Assert.Equal("12% | 11% | 12%", Rows("SELECT usual_hydrogen_share, low_hydrogen_share, high_hydrogen_share FROM routes WHERE from_stop = 'Everus Harbor' AND to_stop = 'Lorville'"));
        Assert.Equal("5 | 12% | 14% | 40% | 28% | 26% | ", Rows("SELECT hydrogen_leg_count, usual_hydrogen_share, most_hydrogen_share, hydrogen_in_tank_share, left_after_usual_hydrogen_share, left_after_most_hydrogen_share, reason FROM trip_fuel"));
    }

    [Fact]
    public void TheReadings_AreBandedAsTheStatusToolsGiveThem()
    {
        Assert.Equal("18% | low | no | ", Rows("SELECT food_share, food_band, breathable, crime_stat FROM player_now"));
        Assert.Equal("Cutlass Black | 23 minutes | unknown | 2", Rows("SELECT ship, hydrogen_lasts, shields_band, warning_count FROM ship_now"));
    }

    [Fact]
    public async Task Run_WithEveryReadToolWithheld_OffersQueryAndGameActionAlone_AndMeetsEachNeedByQuery()
    {
        var set = LlmMeasure.ReadSet(["question | player_status | how am I doing | expects food", "command | lights_on | turn the lights on"]);
        _llm.Call(("query", """{"sql": "SELECT food_share, food_band FROM player_now"}"""));
        _llm.Answer("Your food reads 18%, low.");
        _llm.Call(("game_action", """{"action": "lights_on"}"""));

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output, withheld: LlmMeasure.EveryReadTool).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal([LlmTools.Query, LlmTools.GameAction], _llm.Requests[0].Tools.Select(t => t.Name));
        Assert.Same(LlmTools.QueryAloneTool, _llm.Requests[0].Tools[0]);
        Assert.True(results[0].AnswersRight);
        Assert.True(results[1].Right);
    }

    [Fact]
    public void TheDescription_IsCounted()
    {
        // The description is on the cached prefix: its length is in docs/crew-member.md "What the Views Measured".
        Assert.InRange(LlmTools.QueryAloneTool.Description.Length, 4_000, 5_000);
    }

    /// <summary>
    /// The description names every view with each of its columns, the quantum columns of <c>trip_fuel</c> as "the same
    /// for quantum", and every function the queries may call but SQLite's plain ones.
    /// </summary>
    [Fact]
    public void TheDescription_NamesEveryViewAndColumn_AndTheFunctions()
    {
        var description = LlmTools.QueryAloneTool.Description;
        foreach (var view in QueryViews.Names)
        {
            var run = _store.Tool.Run($"SELECT * FROM {view} LIMIT 1");
            Assert.Null(run.Refused);
            using var json = System.Text.Json.JsonDocument.Parse(run.Json);
            var columns = json.RootElement.GetProperty("columns").EnumerateArray().Select(c => c.GetString()!)
                .Where(c => !(view == "trip_fuel" && c.Contains("quantum", StringComparison.Ordinal)));
            var listed = System.Text.RegularExpressions.Regex.Match(description, $@"\b{view}\(([^)]*)\)").Groups[1].Value;
            Assert.All(columns, c => Assert.Contains(c, listed.Split(", "), StringComparer.Ordinal));
        }

        Assert.All(["place_named(", "distance_km(", "pooled_rate(", "median(", "percentile_cont("], f => Assert.Contains(f, description, StringComparison.Ordinal));
        Assert.Contains("and the same for quantum", description, StringComparison.Ordinal);
    }

    [Fact]
    public void AFunctionsEmptyText_IsEmptyText_NotNull()
    {
        using var connection = Quartermaster.Store.Queries.QueryConnection.Open(
            ":memory:", [], [], [], [], [], [new("blank", 0, _ => string.Empty), new("odd", 0, _ => 1.5m)]);

        Assert.Equal(1L, connection.Run("SELECT blank() = '' AS same_count", 1).Rows[0][0]);
        Assert.Throws<Quartermaster.Store.Queries.QueryRefusedException>(() => connection.Run("SELECT odd() AS odd_count", 1));
    }

    /// <summary>The rows a fixed query gives, each value as the result writes it, an empty value for a null, joined.</summary>
    private string Rows(string sql)
    {
        var run = _store.Tool.Run(sql);
        Assert.Null(run.Refused);
        using var json = System.Text.Json.JsonDocument.Parse(run.Json);
        return string.Join(" | ", json.RootElement.GetProperty("rows").EnumerateArray().SelectMany(r => r.EnumerateArray()).Select(v => v.GetString() ?? string.Empty))
            .Replace(Today, "today", StringComparison.Ordinal);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
