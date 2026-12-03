using System.Text;
using Quartermaster.ConsoleCommands;
using Quartermaster.Tests.Voice;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.ConsoleCommands;

/// <summary>
/// The spike of #391: the made-up store's views answer every line of the query set and the scenario set with what the
/// line expects, by a fixed query, so that a miss in a run is the model's and not the store's; and the <c>query</c> mode
/// of <see cref="LlmMeasure"/>.
/// </summary>
public sealed class MadeUpStoreTests : IDisposable
{
    private static readonly FixedTime Clock = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
    private const string Today = "2026-12-10";
    private const string ThisMonth = "2026-12";
    private const string LastMonth = "2026-11";

    private readonly MadeUpStore _store = new(Clock);
    private readonly FakeLlmClient _llm = new();
    private readonly FakeKeyStore _keys = new() { Keys = { ["anthropic"] = "sk-ant-api03-key000000000000" } };
    private readonly StringWriter _output = new();

    public void Dispose()
    {
        _store.Dispose();
        _output.Dispose();
    }

    /// <summary>A fixed query for each line that needs <c>query</c>, by its words.</summary>
    private static readonly Dictionary<string, string> Reference = new(StringComparer.Ordinal)
    {
        ["what did that run make"] = "SELECT profit_auec FROM runs ORDER BY run DESC LIMIT 1",
        ["what do I earn at Everus Harbor"] = $"SELECT sum(profit_auec) AS profit_auec FROM runs WHERE stop = 'Everus Harbor' AND month = '{ThisMonth}'",
        ["how much did I spend at Lorville"] = $"SELECT sum(amount_auec) AS spent_auec FROM running_costs WHERE stop = 'Lorville' AND month = '{ThisMonth}'",
        ["what did I spend on ammunition last month"] = $"SELECT sum(amount_auec) AS spent_auec FROM running_costs WHERE kind = 'ammunition' AND month = '{LastMonth}'",
        ["do I have any runs still open"] = "SELECT count(*) AS open_count FROM open_runs",
        ["will I make it"] = Usual,
        ["how much fuel does the run to Lorville usually take"] = "SELECT median(hydrogen_share) AS usual_share FROM legs WHERE to_stop = 'Lorville' AND left_out IS NULL",
        ["what did the Cutlass make after its running costs this month"] = $"SELECT (SELECT sum(profit_auec) FROM runs WHERE ship = 'Cutlass Black' AND month = '{ThisMonth}') - (SELECT sum(amount_auec) FROM running_costs WHERE ship = 'Cutlass Black' AND month = '{ThisMonth}' AND counted = 'outside runs') AS profit_auec",
        ["what did mining make this month"] = $"SELECT sum(profit_auec) AS profit_auec FROM runs WHERE activity = 'mining' AND month = '{ThisMonth}'",
        ["when was I last at Lorville"] = "SELECT day FROM stops WHERE stop = 'Lorville' ORDER BY day DESC LIMIT 1",
        ["where did I pay the most for repairs"] = "SELECT stop, sum(amount_auec) AS paid_auec FROM running_costs WHERE kind = 'repair' GROUP BY stop ORDER BY paid_auec DESC LIMIT 1",
        ["where do I earn the most"] = "SELECT stop, sum(profit_auec) AS profit_auec FROM runs GROUP BY stop ORDER BY profit_auec DESC LIMIT 1",
        ["where have I been today"] = $"SELECT from_stop, to_stop FROM legs WHERE day = '{Today}' ORDER BY leg",
        ["where is Lorville"] = "SELECT place, kind, on_place, body FROM places WHERE place LIKE 'Lorville'",
        ["where's the nearest clinic"] = "SELECT p.place, p.km_from_here FROM places p JOIN place_services s ON s.place = p.place WHERE s.service = 'medical' ORDER BY p.km_from_here LIMIT 1",
        ["where is Miler's Rest"] = "SELECT place, body FROM places WHERE place LIKE 'Mil%'",
        ["how far is Lorville from Everus Harbor"] = "SELECT distance_km FROM distances WHERE from_place = 'Lorville' AND to_place = 'Everus Harbor'",
        ["where's the nearest refinery to Lorville"] = "SELECT d.to_place, d.distance_km FROM distances d JOIN place_services s ON s.place = d.to_place WHERE d.from_place = 'Lorville' AND s.service = 'refinery' ORDER BY d.distance_km LIMIT 1",
        ["tell me about Lorville"] = "SELECT place, kind, body FROM places WHERE place = 'Lorville'",
        ["which stations orbit Hurston"] = "SELECT place FROM places WHERE on_place = 'Hurston' AND kind = 'station'",
        ["where am I"] = "SELECT place, body FROM now",
        ["how many stations orbit Hurston"] = "SELECT count(*) AS station_count FROM places WHERE on_place = 'Hurston' AND kind = 'station'",
        ["how much did I spend on fuel this month in all"] = $"SELECT sum(amount_auec) AS spent_auec FROM running_costs WHERE kind = 'fuel' AND month = '{ThisMonth}'",
        ["how far is the place I earn most from here"] = "SELECT r.stop, p.km_from_here FROM runs r JOIN places p ON p.place = r.stop GROUP BY r.stop ORDER BY sum(r.profit_auec) DESC LIMIT 1",
        ["where did I pay for fuel on today's route"] = $"SELECT DISTINCT stop FROM running_costs WHERE kind = 'fuel' AND day = '{Today}' AND stop IN (SELECT from_stop FROM legs WHERE day = '{Today}')",
        ["what else is on the moon I earn most at"] = "SELECT place FROM places WHERE kind <> 'moon' AND body = (SELECT r.body FROM runs r JOIN places p ON p.place = r.body WHERE p.kind = 'moon' GROUP BY r.body ORDER BY sum(r.profit_auec) DESC LIMIT 1)",
        ["when was I last at the nearest refinery"] = "SELECT stop, day FROM stops WHERE stop = (SELECT p.place FROM places p JOIN place_services v ON v.place = p.place WHERE v.service = 'refinery' AND p.km_from_here > 0 ORDER BY p.km_from_here LIMIT 1) ORDER BY day DESC LIMIT 1",
        ["will I make it, and if not where's the nearest refuel"] = Usual,
        ["what did I pay for repairs here before"] = "SELECT sum(c.amount_auec) AS paid_auec FROM running_costs c JOIN now n ON c.stop = n.place WHERE c.kind = 'repair'",
        ["what do contracts in the Cutlass earn per hour"] = "SELECT pooled_rate(profit_auec, hours) AS rate_per_hour FROM runs WHERE activity = 'contract' AND ship LIKE '%Cutlass%'",
        ["which faction pays best in the Cutlass"] = "SELECT faction, pooled_rate(profit_auec, hours) AS rate_per_hour FROM runs WHERE ship LIKE '%Cutlass%' AND faction IS NOT NULL GROUP BY faction ORDER BY rate_per_hour DESC LIMIT 1",
        ["what did Crusader Security pay me in the Cutlass this month"] = $"SELECT sum(profit_auec) AS profit_auec FROM runs WHERE faction = 'Crusader Security' AND ship LIKE '%Cutlass%' AND month = '{ThisMonth}'",
        ["what did each ship make from contracts last month"] = $"SELECT ship, sum(profit_auec) AS profit_auec FROM runs WHERE activity = 'contract' AND month = '{LastMonth}' GROUP BY ship",
        ["which ship earns the most per hour mining"] = "SELECT ship, pooled_rate(profit_auec, hours) AS rate_per_hour FROM runs WHERE activity = 'mining' GROUP BY ship ORDER BY rate_per_hour DESC LIMIT 1",
        ["what do I still need for the Ardent power plant"] = "SELECT material, short_scu FROM still_needed WHERE blueprint LIKE 'Ardent%' AND short_scu > 0",
        ["can I craft the Ardent power plant yet"] = "SELECT material, short_scu FROM still_needed WHERE blueprint LIKE 'Ardent%' AND short_scu > 0",
        ["who gives the Ardent blueprint"] = "SELECT faction, standing, contract FROM blueprint_sources WHERE blueprint LIKE 'Ardent%'",
        ["what standing do I need for the Ardent blueprint"] = "SELECT faction, standing FROM blueprint_sources WHERE blueprint LIKE 'Ardent%'",
        ["how are the shields on a stock Asgard"] = "SELECT stock_shield_hp, stock_shield_regen_per_second FROM ships WHERE ship = 'Asgard'",
        ["how do the Cutlass's shields compare with the Asgard's"] = "SELECT ship, stock_shield_hp FROM ships WHERE ship IN ('Cutlass Black', 'Asgard')",
        ["what are the Ardent power plant's stats"] = "SELECT * FROM components WHERE component = 'Ardent'",
        ["how does the Ardent compare with the Cutlass's stock power plant"] = "SELECT a.power_output - c.power_output AS more_output FROM components a, stock_components s JOIN components c ON c.component = s.component WHERE a.component = 'Ardent' AND s.ship = 'Cutlass Black' AND s.type = 'power_plant'",
        ["how much Agricium do I have"] = "SELECT sum(quantity) AS quantity_count FROM held WHERE name = 'Agricium'",
        ["where did I leave the Rampart shield generator"] = "SELECT place FROM held WHERE name LIKE 'Rampart%'",
    };

    private const string Usual = "SELECT median(l.hydrogen_share) AS usual_share, n.hydrogen_share AS in_tank_share, n.hydrogen_share - median(l.hydrogen_share) AS left_share FROM legs l, now n WHERE l.from_stop = n.place AND l.to_stop = n.target AND l.left_out IS NULL";

    /// <summary>What a line expects that its answer words, where the result gives it otherwise: today as its date, a count in digits.</summary>
    private static readonly Dictionary<string, string> InTheResult = new(StringComparer.Ordinal)
    {
        ["today"] = Today,
    };

    public static TheoryData<string, string> QueryLines()
    {
        var lines = new TheoryData<string, string>();
        foreach (var file in new[] { "llm-query-set.txt", "llm-scenario-set.txt" })
        {
            foreach (var utterance in LlmMeasure.ReadSet(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", file))).Where(u => u.Expected.Contains(LlmTools.Query)))
            {
                lines.Add(file, utterance.Words);
            }
        }

        return lines;
    }

    [Theory]
    [MemberData(nameof(QueryLines))]
    public void EveryQueryLine_IsAnsweredByTheStore_WithWhatItExpects(string file, string words)
    {
        var utterance = LlmMeasure.ReadSet(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", file))).Single(u => u.Words == words);
        Assert.True(Reference.TryGetValue(words, out var sql), $"no fixed query for \"{words}\"");

        var run = _store.Tool.Run(sql);

        Assert.Null(run.Refused);
        using var json = System.Text.Json.JsonDocument.Parse(run.Json);
        var result = string.Join(" | ", json.RootElement.GetProperty("rows").EnumerateArray().SelectMany(r => r.EnumerateArray()).Select(v => v.GetString()));
        var expects = utterance.ExpectedWords.Select(group => (IReadOnlyList<string>)[.. group.Select(w => InTheResult.GetValueOrDefault(w, w))]).ToList();
        Assert.Empty(LlmMeasure.Missing(expects, [result]));
    }

    [Fact]
    public void TheSets_HoldTheMeasureSetsQuestions_AndFifteenScenarios()
    {
        var measure = LlmMeasure.ReadSet(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", "llm-measure-set.txt"))).Where(u => !u.IsCommand).ToList();
        var query = LlmMeasure.ReadSet(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", "llm-query-set.txt")));
        var scenarios = LlmMeasure.ReadSet(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", "llm-scenario-set.txt")));

        Assert.Equal(measure.Select(u => (u.Words, u.Situation, u.Unrelated, u.NoteItems.Count)), query.Select(u => (u.Words, u.Situation, u.Unrelated, u.NoteItems.Count)));
        Assert.All(query.Zip(measure), pair => Assert.True(
            pair.First.Expected.SequenceEqual([LlmTools.Query]) || pair.First.Expected.SequenceEqual(pair.Second.Expected),
            pair.First.Words));
        Assert.All(query.Where(u => u.Expected.Contains(LlmTools.Query)), u => Assert.NotEmpty(u.ExpectedWords));
        Assert.Equal(15, scenarios.Count);
        Assert.All(scenarios, u => Assert.Equal([LlmTools.Query], u.Expected));
        Assert.All(scenarios, u => Assert.NotEmpty(u.ExpectedWords));
    }

    [Fact]
    public void ReadSet_Expects_IsGroupsOfAlternatives()
    {
        var utterance = Assert.Single(LlmMeasure.ReadSet(["question | query | what did mining make | heart rate high | unrelated | expects 41,000/55,000; Lorville"]));

        Assert.True(utterance.Unrelated);
        Assert.Equal([["41,000", "55,000"], ["Lorville"]], utterance.ExpectedWords);
    }

    [Theory]
    [InlineData("Mining made 41,000 this month.", true)]
    [InlineData("Mining made 41,000,000 this month.", false)]
    [InlineData("Mining made 141,000 this month.", false)]
    [InlineData("Mining made 41,000.5 this month.", false)]
    public void Missing_MatchesAFigureAsAWhole(string answer, bool holds) =>
        Assert.Equal(holds, LlmMeasure.Missing([["41,000"]], [answer]).Count == 0);

    [Fact]
    public void AComputedColumn_WithNoUnit_OrWithText_IsAnError()
    {
        var unnamed = _store.Tool.Run("SELECT sum(profit_auec) FROM runs");
        var text = _store.Tool.Run("SELECT max(day) AS last_count FROM stops");

        Assert.Contains("has no unit", unnamed.Refused, StringComparison.Ordinal);
        Assert.Contains("gave text", text.Refused, StringComparison.Ordinal);
    }

    [Fact]
    public void AResult_IsRoundedByItsUnit_AndGivesItsNames()
    {
        var run = _store.Tool.Run("SELECT ship, pooled_rate(profit_auec, hours) AS rate_per_hour, sum(hours) AS hours FROM runs WHERE activity = 'contract' GROUP BY ship");

        Assert.Equal("""{"columns":["ship","rate_per_hour","hours"],"rows":[["Cutlass Black","22,600","4.8"]],"count":"1"}""", Encoding.UTF8.GetString(run.Json.Span));
        Assert.Equal(["Cutlass Black"], run.Names);
    }

    [Fact]
    public void ParseQuery_TakesOneSqlOfAtMostTwoKiB()
    {
        using var taken = System.Text.Json.JsonDocument.Parse("""{"sql": "SELECT ship FROM runs"}""");
        using var tooLong = System.Text.Json.JsonDocument.Parse($$"""{"sql": "SELECT ship FROM runs WHERE ship = '{{new string('x', StoreQueryTool.MostSqlCharacters)}}'"}""");
        using var other = System.Text.Json.JsonDocument.Parse("""{"sql": "SELECT ship FROM runs", "limit": 3}""");

        Assert.Equal(LlmTools.Query, LlmTools.Parse("1", LlmTools.Query, taken.RootElement).Checked.Name);
        Assert.False(LlmTools.Parse("1", LlmTools.Query, taken.RootElement).IsAction);
        Assert.Equal("a value is missing or not allowed", Assert.IsType<RefusedCall>(LlmTools.Parse("2", LlmTools.Query, tooLong.RootElement).Value).Reason);
        Assert.Equal("a parameter is not the tool's", Assert.IsType<RefusedCall>(LlmTools.Parse("3", LlmTools.Query, other.RootElement).Value).Reason);
    }

    [Fact]
    public void AQuery_OutsideTheViews_IsRefused()
    {
        var run = _store.Tool.Run("SELECT * FROM history.runs");

        Assert.NotNull(run.Refused);
        Assert.Empty(run.Names);
    }

    [Fact]
    public async Task Run_WithQuery_OffersQuery_AndCountsAnAnswerHoldingWhatItMust()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | query | what did mining make this month | expects 41,000",
            "question | query | what did mining make last month | expects 14,000",
        ]);
        _llm.Call(("query", $$"""{"sql": "SELECT sum(profit_auec) AS profit_auec FROM runs WHERE activity = 'mining' AND month = '{{LlmMeasureMonth()}}'"}"""));
        _llm.Answer("Mining made 41,000 this month.");
        _llm.Call(("query", """{"sql": "SELECT * FROM history.runs"}"""));
        _llm.Answer("Mining made 14,000 last month.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output, query: true).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal([LlmTools.Query, "hydrogen_at_this_burn", "player_status", "ship_status", "game_action"], _llm.Requests[0].Tools.Select(t => t.Name));
        Assert.True(results[0].AnswersRight);
        Assert.False(results[1].AnswersRight);
        Assert.Equal(", failed the number check", LlmMeasure.Checked(results[1]));
        var printed = _output.ToString();
        Assert.Contains("  query, ", printed, StringComparison.Ordinal);
        Assert.Contains("refused: not allowed", printed, StringComparison.Ordinal);
        Assert.Contains("Questions answered right, holding what they must and passing the number check 1 of 2; queries refused 1 of 2", printed, StringComparison.Ordinal);
    }

    /// <summary>This month as the measure's own clock gives it, since <see cref="LlmMeasure"/> runs on the system's.</summary>
    private static string LlmMeasureMonth() => DateTime.Now.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
