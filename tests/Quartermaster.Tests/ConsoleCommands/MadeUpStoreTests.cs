using System.Text;
using Quartermaster.ConsoleCommands;
using Quartermaster.Tests.Voice;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.ConsoleCommands;

/// <summary>
/// The made-up crew member's store of <c>measure-llm</c>: its views answer every <c>query</c> line of the measure set
/// with what the line expects, by a fixed query, so that a miss in a run is the model's and not the store's; it holds
/// the made-up ledger's places; and <see cref="LlmMeasure"/> offers <c>query</c> over it beside every fixed tool.
/// </summary>
public sealed class MadeUpStoreTests : IDisposable
{
    private static readonly FixedTime Clock = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
    private const string ThisMonth = "2026-12";

    private readonly MadeUpStore _store = new(Clock);
    private readonly FakeLlmClient _llm = new();
    private readonly FakeKeyStore _keys = new() { Keys = { ["anthropic"] = "sk-ant-api03-key000000000000" } };
    private readonly StringWriter _output = new();

    public void Dispose()
    {
        _store.Dispose();
        _output.Dispose();
    }

    private const string Here = "(SELECT place FROM now)";

    /// <summary>
    /// A fixed query, or several, for each question of the measure set that needs a tool, by its words, which answers
    /// it from the views as <c>query</c> would with every tool that reads withheld.
    /// </summary>
    private static readonly Dictionary<string, string[]> Reference = new(StringComparer.Ordinal)
    {
        ["what did that run make"] = ["SELECT profit_auec FROM runs ORDER BY run DESC LIMIT 1"],
        ["what do I earn at Everus Harbor"] = ["SELECT sum(profit_auec) AS profit_auec, pooled_rate(profit_auec, hours) AS rate_per_hour FROM runs WHERE stop LIKE '%Everus%'"],
        ["how much did I spend at Lorville"] = ["SELECT sum(amount_auec) AS paid_auec FROM running_costs WHERE stop LIKE '%Lorville%'"],
        ["what did I spend on ammunition last month"] = [$"SELECT sum(amount_auec) AS spent_auec FROM running_costs WHERE kind = 'ammunition' AND month = '{LastMonth}'"],
        ["do I have any runs still open"] = ["SELECT open_run_count FROM books"],
        ["will I make it"] = ["SELECT usual_hydrogen_share, left_after_usual_hydrogen_share FROM trip_fuel"],
        ["how much fuel does the run to Lorville usually take"] = ["SELECT from_stop, usual_hydrogen_share FROM routes WHERE to_stop LIKE '%Lorville%' AND leg_count >= 4"],
        ["what did the Cutlass make after its running costs this month"] = [$"SELECT profit_after_running_costs_auec FROM ship_months WHERE ship LIKE '%Cutlass%' AND month = '{ThisMonth}'"],
        ["what did mining make this month"] = [$"SELECT sum(profit_auec) AS profit_auec FROM runs WHERE activity = 'mining' AND month = '{ThisMonth}'"],
        ["when was I last at Lorville"] = ["SELECT day FROM stops WHERE stop LIKE '%Lorville%' ORDER BY leg DESC LIMIT 1"],
        ["where do I earn the most"] = ["SELECT stop, sum(profit_auec) AS profit_auec FROM runs GROUP BY stop ORDER BY profit_auec DESC LIMIT 1"],
        ["where have I been today"] = [$"SELECT from_stop, to_stop FROM legs WHERE day = '{Today}' ORDER BY leg"],
        ["how long can I fly at this burn"] = ["SELECT hydrogen_lasts FROM ship_now"],
        ["how am I doing"] = ["SELECT food_share, food_band FROM player_now"],
        ["how's my ship"] = ["SELECT light, level FROM warnings_now"],
        ["where's the nearest clinic"] = [$"SELECT DISTINCT place, distance_km(place, {Here}) AS distance_km FROM places WHERE service = 'medical' AND distance_km > 0 ORDER BY distance_km LIMIT 1"],
        ["where is Miler's Rest"] = ["SELECT DISTINCT place, kind, body FROM places WHERE place = place_named('Miler''s Rest')"],
        ["how far is Lorville from Everus Harbor"] = ["SELECT distance_km('Lorville', 'Everus Harbor') AS distance_km"],
        ["where's the nearest refinery to Lorville"] = ["SELECT DISTINCT place, distance_km(place, 'Lorville') AS distance_km FROM places WHERE service = 'refinery' AND distance_km > 0 ORDER BY distance_km LIMIT 1"],
        ["tell me about Lorville"] = ["SELECT DISTINCT place, kind, body, description FROM places WHERE place = place_named('Lorville')"],
        ["where am I"] = ["SELECT place, body, jurisdiction FROM now"],
        ["what do bounties in the Cutlass earn per hour"] = ["SELECT pooled_rate(profit_auec, hours) AS rate_per_hour FROM runs WHERE activity = 'contract' AND ship LIKE '%Cutlass%'"],
        ["which faction pays best in the Cutlass"] = ["SELECT faction, pooled_rate(profit_auec, hours) AS rate_per_hour FROM runs WHERE ship LIKE '%Cutlass%' AND faction IS NOT NULL GROUP BY faction ORDER BY rate_per_hour DESC LIMIT 1"],
        ["what did Crusader Security pay me in the Cutlass this month"] = [$"SELECT sum(profit_auec) AS profit_auec FROM runs WHERE faction = 'Crusader Security' AND ship LIKE '%Cutlass%' AND month = '{ThisMonth}'"],
        ["how many legs has the Cutlass flown this month"] = [$"SELECT count(*) AS leg_count FROM legs WHERE ship LIKE '%Cutlass%' AND month = '{ThisMonth}'"],
        ["how many stations orbit Hurston"] = ["SELECT count(DISTINCT place) AS station_count FROM places WHERE kind = 'station' AND on_place = 'Hurston'"],
        ["how much did I spend on fuel this month in all"] = [$"SELECT sum(amount_auec) AS spent_auec FROM running_costs WHERE kind = 'fuel' AND month = '{ThisMonth}'"],
        ["how far is the place I earn most from here"] = [$"SELECT stop, sum(profit_auec) AS profit_auec, distance_km(stop, {Here}) AS distance_km FROM runs GROUP BY stop ORDER BY profit_auec DESC LIMIT 1"],
        ["where did I pay for fuel on today's route"] = [$"SELECT stop, amount_auec FROM running_costs WHERE kind = 'fuel' AND day = '{Today}'"],
        ["what else is on the moon I earn most at"] = ["SELECT DISTINCT place FROM places WHERE on_place = (SELECT body FROM runs WHERE body IN (SELECT place FROM places WHERE kind = 'moon') GROUP BY body ORDER BY sum(profit_auec) DESC LIMIT 1)"],
        ["when was I last at the nearest refinery"] = [$"SELECT day FROM stops WHERE stop = (SELECT place FROM places WHERE service = 'refinery' AND distance_km(place, {Here}) > 0 ORDER BY distance_km(place, {Here}) LIMIT 1) ORDER BY leg DESC LIMIT 1"],
        ["will I make it, and if not where's the nearest refuel"] = ["SELECT usual_hydrogen_share, left_after_usual_hydrogen_share FROM trip_fuel"],
        ["what did I pay for repairs here before"] = [$"SELECT sum(amount_auec) AS paid_auec FROM running_costs WHERE kind = 'repair' AND stop = {Here}"],
        ["give me a status report"] = ["SELECT food_share, food_band FROM player_now", "SELECT light FROM warnings_now"],
    };

    private const string LastMonth = "2026-11";
    private const string Today = "2026-12-10";

    /// <summary>
    /// A fixed query for each line of the fixed tools' set, by its words, which answers it from the views as a query
    /// would with the line's tool withheld; null for a line no view can answer, whose tool the views leave out.
    /// </summary>
    private static readonly Dictionary<string, string?> ToolReference = new(StringComparer.Ordinal)
    {
        ["what was my last run"] = "SELECT activity, ship, profit_auec FROM runs ORDER BY run DESC LIMIT 1",
        ["how did my last mining trip go"] = "SELECT profit_auec, hours FROM runs WHERE activity = 'mining' ORDER BY run DESC LIMIT 1",
        ["what were my last three runs"] = "SELECT activity, profit_auec FROM runs ORDER BY run DESC LIMIT 3",
        ["what did I spend on fuel this month"] = $"SELECT sum(amount_auec) AS spent_auec FROM running_costs WHERE kind = 'fuel' AND month = '{ThisMonth}'",
        ["what did the Cutlass cost to run this month"] = $"SELECT sum(amount_auec) AS spent_auec FROM running_costs WHERE ship LIKE '%Cutlass%' AND month = '{ThisMonth}'",
        ["what did I spend on ammunition last month"] = $"SELECT sum(amount_auec) AS spent_auec FROM running_costs WHERE kind = 'ammunition' AND month = '{LastMonth}'",
        ["where did I pay the most for repairs"] = "SELECT stop, sum(amount_auec) AS paid_auec FROM running_costs WHERE kind = 'repair' GROUP BY stop ORDER BY paid_auec DESC LIMIT 1",
        ["how much did I spend at Lorville this month"] = $"SELECT sum(amount_auec) AS paid_auec FROM running_costs WHERE stop LIKE '%Lorville%' AND month = '{ThisMonth}'",
        ["where did I pay for fuel this month"] = $"SELECT stop, sum(amount_auec) AS paid_auec FROM running_costs WHERE kind = 'fuel' AND month = '{ThisMonth}' GROUP BY stop",
        ["where do I earn the most this month"] = $"SELECT stop, sum(profit_auec) AS profit_auec FROM runs WHERE month = '{ThisMonth}' GROUP BY stop ORDER BY profit_auec DESC LIMIT 1",
        ["what do I earn at Everus Harbor this month"] = $"SELECT sum(profit_auec) AS profit_auec, pooled_rate(profit_auec, hours) AS rate_per_hour FROM runs WHERE stop LIKE '%Everus%' AND month = '{ThisMonth}'",
        ["which moon do I earn most on"] = "SELECT body, sum(profit_auec) AS profit_auec FROM runs WHERE body IN (SELECT place FROM places WHERE kind = 'moon') GROUP BY body ORDER BY profit_auec DESC LIMIT 1",
        ["where have I been today"] = $"SELECT from_stop, to_stop FROM legs WHERE day = '{Today}' ORDER BY leg",
        ["how many legs did I fly today"] = $"SELECT count(*) AS leg_count FROM legs WHERE day = '{Today}'",
        ["how much hydrogen did today's legs use"] = $"SELECT to_stop, hydrogen_share FROM legs WHERE day = '{Today}' AND spoiled IS NULL ORDER BY leg",
        ["when was I last at Green Glade Station"] = "SELECT day FROM stops WHERE stop LIKE '%Green Glade%' ORDER BY leg DESC LIMIT 1",
        ["when was I last on Arial"] = "SELECT day FROM stops WHERE body = 'Arial' ORDER BY leg DESC LIMIT 1",
        ["how many times have I been to Lorville"] = "SELECT count(*) AS visit_count FROM stops WHERE stop LIKE '%Lorville%'",
        ["do I have any runs still open"] = null,
        ["what are my open runs costing me so far"] = null,
        ["will I make it"] = "SELECT median(l.hydrogen_share) AS usual_share, n.hydrogen_share - median(l.hydrogen_share) AS left_share FROM legs l JOIN now n ON l.ship = n.ship AND l.from_stop = n.place AND l.to_stop = n.target WHERE l.spoiled IS NULL",
        ["how much hydrogen will this jump take"] = "SELECT median(l.hydrogen_share) AS usual_share FROM legs l JOIN now n ON l.ship = n.ship AND l.from_stop = n.place AND l.to_stop = n.target WHERE l.spoiled IS NULL",
        ["will my fuel last to Lorville"] = "SELECT median(l.hydrogen_share) AS usual_share, n.hydrogen_share - median(l.hydrogen_share) AS left_share FROM legs l JOIN now n ON l.ship = n.ship AND l.from_stop = n.place WHERE l.to_stop LIKE '%Lorville%' AND l.spoiled IS NULL",
        ["how much fuel does the run to Lorville usually take"] = "SELECT median(hydrogen_share) AS usual_share, count(*) AS leg_count FROM legs WHERE to_stop LIKE '%Lorville%' AND spoiled IS NULL",
        ["which of my routes burns the most hydrogen"] = "SELECT from_stop, to_stop, median(hydrogen_share) AS usual_share FROM legs WHERE spoiled IS NULL GROUP BY from_stop, to_stop ORDER BY usual_share DESC LIMIT 1",
        ["how much fuel does Miller's Rest to Everus Harbor take"] = "SELECT hydrogen_share FROM legs WHERE from_stop LIKE '%Miller%' AND to_stop LIKE '%Everus%' AND spoiled IS NULL",
        ["what did mining make this month"] = $"SELECT sum(profit_auec) AS profit_auec FROM runs WHERE activity = 'mining' AND month = '{ThisMonth}'",
        ["which activity pays best per hour"] = "SELECT activity, pooled_rate(profit_auec, hours) AS rate_per_hour FROM runs GROUP BY activity ORDER BY rate_per_hour DESC LIMIT 1",
        ["what's the spread of my mining runs per hour"] = "SELECT rate_per_hour FROM runs WHERE activity = 'mining'",
        ["what did the Cutlass make after its running costs this month"] = $"SELECT (SELECT sum(profit_auec) FROM runs WHERE ship LIKE '%Cutlass%' AND month = '{ThisMonth}') - (SELECT sum(amount_auec) FROM running_costs WHERE ship LIKE '%Cutlass%' AND month = '{ThisMonth}' AND against_run = 'no') AS profit_auec",
    };

    private static IReadOnlyList<MeasuredUtterance> MeasureSet() =>
        LlmMeasure.ReadSet(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", "llm-measure-set.txt")));

    private static IReadOnlyList<MeasuredUtterance> FixedToolsSet() =>
        LlmMeasure.ReadSet(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", "llm-fixed-tools-set.txt")));

    public static TheoryData<string> QuestionLines() => [.. MeasureSet().Where(u => !u.IsCommand && !u.NeedsNoTool).Select(u => u.Words)];

    public static TheoryData<string> FixedToolLines() => [.. FixedToolsSet().Select(u => u.Words)];

    /// <summary>
    /// Every question of the measure set that needs a tool says what its answer must hold, and a fixed query over the
    /// made-up store holds it, today's date said as today, so that a miss through <c>query</c> is the model's.
    /// </summary>
    [Theory]
    [MemberData(nameof(QuestionLines))]
    public void EveryQuestion_IsAnsweredByTheStore_WithWhatItExpects(string words)
    {
        var utterance = MeasureSet().Single(u => u.Words == words);
        Assert.True(Reference.TryGetValue(words, out var queries), $"no fixed query for \"{words}\"");
        Assert.NotEmpty(utterance.ExpectedWords);

        Assert.Empty(LlmMeasure.Missing(utterance.ExpectedWords, queries.Select(sql => Rows(sql).Replace(Today, "today", StringComparison.Ordinal))));
    }

    /// <summary>
    /// Each line of the fixed tools' set is answered from the views with what it expects, today's date said as today,
    /// so that a miss with its tool withheld is the model's; a line no view answers is one whose facts the views leave
    /// out (docs/crew-member.md "The Views").
    /// </summary>
    [Theory]
    [MemberData(nameof(FixedToolLines))]
    public void EveryFixedToolLine_IsAnsweredByTheViews_WithWhatItExpects(string words)
    {
        var utterance = FixedToolsSet().Single(u => u.Words == words);
        Assert.True(ToolReference.TryGetValue(words, out var sql), $"no fixed query for \"{words}\"");
        Assert.NotEmpty(utterance.ExpectedWords);
        if (sql is null)
        {
            Assert.Equal([LlmTools.LedgerStatus], utterance.Expected);
            return;
        }

        Assert.Empty(LlmMeasure.Missing(utterance.ExpectedWords, [Rows(sql).Replace(Today, "today", StringComparison.Ordinal)]));
    }

    [Fact]
    public void TheFixedToolsSet_HasLinesForEachToolWithholdable_AndNoOther()
    {
        var set = FixedToolsSet();

        Assert.All(set, u => Assert.Single(u.Expected));
        Assert.Equal(LlmMeasure.Withholdable.Order(StringComparer.Ordinal), set.Select(u => u.Expected[0]).Distinct().Order(StringComparer.Ordinal));
        Assert.All(LlmMeasure.Withholdable, tool => Assert.True(LlmMeasure.Needing(set, tool).Count >= 2, tool));
        Assert.True(set.Count <= ExchangeBudget.Most);
    }

    /// <summary>The rows a fixed query gives, each value as the result writes it, joined.</summary>
    private string Rows(string sql)
    {
        var run = _store.Tool.Run(sql);
        Assert.Null(run.Refused);
        using var json = System.Text.Json.JsonDocument.Parse(run.Json);
        return string.Join(" | ", json.RootElement.GetProperty("rows").EnumerateArray().SelectMany(r => r.EnumerateArray()).Select(v => v.GetString()));
    }

    [Fact]
    public void TheStore_HoldsTheMadeUpLedgersPlaces_AndThePlayerWhereItIs()
    {
        var places = _store.Tool.Run("SELECT DISTINCT place FROM places ORDER BY place");
        var now = _store.Tool.Run("SELECT place, ship, target FROM now");

        Assert.Equal(
            MadeUpLedger.MadeUpPlaces().Places.Select(p => p.Name).Distinct().Order(StringComparer.Ordinal),
            places.Names.Order(StringComparer.Ordinal));
        Assert.Equal(["Everus Harbor", "Cutlass Black", "Lorville"], now.Names);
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
    public async Task Run_OffersQueryBesideEveryFixedTool_CountsAnAnswerHoldingWhatItMust_AndNamesWhatTheGuardsMiss()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | query | what did mining make this month | expects 41,000",
            "question | query | what did mining make last month | expects 14,000",
            "question | query | what do contracts earn per hour | expects 22,600",
        ]);
        _llm.Call(("query", $$"""{"sql": "SELECT sum(profit_auec) AS profit_auec FROM runs WHERE activity = 'mining' AND month = '{{LlmMeasureMonth()}}'"}"""));
        _llm.Answer("Mining made 41,000 this month.");
        _llm.Call(("query", """{"sql": "SELECT * FROM history.runs"}"""));
        _llm.Answer("Mining made 14,000 last month.");
        _llm.Call(("query", """{"sql": "SELECT avg(rate_per_hour) AS rate_per_hour, sum(profit_auec) * 1 AS profit_auec FROM runs WHERE activity = 'contract'"}"""));
        _llm.Answer("Contracts earn 22,600 an hour.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal(LlmTools.All.Select(t => t.Name), _llm.Requests[0].Tools.Select(t => t.Name));
        Assert.True(results[0].AnswersRight);
        Assert.False(results[1].AnswersRight);
        Assert.Equal(", failed the number check", LlmMeasure.Checked(results[1]));
        var printed = _output.ToString();
        Assert.Contains("  query, ", printed, StringComparison.Ordinal);
        Assert.Contains("refused: not allowed", printed, StringComparison.Ordinal);
        Assert.Contains($", {StoreQueryTool.ArithmeticOnItsNumbers}: SELECT avg(", printed, StringComparison.Ordinal);
        Assert.Contains("Questions answered right, holding what they must and passing the number check 1 of 3; queries refused 1 of 3", printed, StringComparison.Ordinal);
        Assert.Contains($"queries with {StoreQueryTool.ArithmeticOnItsNumbers} 1, with {StoreQueryTool.AverageOfRates} 0", printed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_WithAToolWithheld_OffersEveryOtherTool_MeetsItsNeedByQuery_AndChecksWhatTheLineExpects()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | earnings | what did mining make this month | expects 41,000",
            "question | earnings | what did mining make last month | expects 14,000",
        ]);
        _llm.Call(("query", $$"""{"sql": "SELECT sum(profit_auec) AS profit_auec FROM runs WHERE activity = 'mining' AND month = '{{LlmMeasureMonth()}}'"}"""));
        _llm.Answer("Mining made 41,000 this month.");
        _llm.Call(("query", $$"""{"sql": "SELECT sum(profit_auec) AS profit_auec FROM runs WHERE activity = 'mining' AND month = '{{LlmMeasureMonth()}}'"}"""));
        _llm.Answer("Mining made 41,000 last month.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output, withheld: LlmTools.Earnings).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal(LlmTools.All.Select(t => t.Name).Where(n => n != LlmTools.Earnings), _llm.Requests[0].Tools.Select(t => t.Name));
        Assert.True(results[0].Right);
        Assert.True(results[0].AnswersRight);
        Assert.True(results[1].Right);
        Assert.False(results[1].AnswersRight);
        Assert.Contains("thinking off, earnings withheld", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_WithAToolWithheld_RefusesItsCall_AndRunsItNot()
    {
        var set = LlmMeasure.ReadSet(["question | earnings | what did mining make this month | expects 41,000"]);
        _llm.Call(("earnings", """{"period": "this_month", "by": "activity"}"""));
        _llm.Answer("My books don't hold it.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output, withheld: LlmTools.Earnings).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.False(results[0].Right);
        Assert.Empty(results[0].Got);
        var refused = Assert.IsType<ToolResultBlock>(_llm.Requests[1].Messages[^1].Content[0].Value);
        Assert.True(refused.IsError);
        Assert.Contains(Answers.NotOffered, System.Text.Encoding.UTF8.GetString(refused.Content.Span), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_WithEveryTool_ChecksNotWhatAFixedToolsLineExpects()
    {
        var set = LlmMeasure.ReadSet(["question | recent_runs | what was my last run | expects 99,000"]);
        _llm.Call(("recent_runs", """{"count": 1, "activity": "any"}"""));
        _llm.Answer("Your last run made 12,400.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.True(results[0].AnswersRight);
        Assert.Null(results[0].Misses);
    }

    [Fact]
    public void Needing_KeepsTheLinesThatNeedTheTool()
    {
        var set = LlmMeasure.ReadSet(["question | earnings | what did mining make", "question | day_route+costs_by_stop | where did I pay for fuel today", "question | earnings_by_place | where do I earn most"]);

        Assert.Equal(["what did mining make"], LlmMeasure.Needing(set, LlmTools.Earnings).Select(u => u.Words));
        Assert.Equal(3, LlmMeasure.Needing(set, LlmMeasure.EveryLedgerTool).Count);
    }

    [Fact]
    public async Task Run_WithEveryLedgerToolWithheld_OffersQueryAndTheOtherTools_AndNoLedgerTool()
    {
        var set = LlmMeasure.ReadSet(["question | day_route+costs_by_stop | where did I pay for fuel today | expects 600"]);
        _llm.Call(("query", """{"sql": "SELECT stop, sum(amount_auec) AS paid_auec FROM running_costs WHERE kind = 'fuel' AND against_run = 'no' AND stop LIKE '%Everus%' GROUP BY stop"}"""));
        _llm.Answer("You paid 600 for fuel at Everus Harbor today.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output, withheld: LlmMeasure.EveryLedgerTool).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal(LlmTools.All.Select(t => t.Name).Except(LlmMeasure.Withholdable), _llm.Requests[0].Tools.Select(t => t.Name));
        Assert.True(results[0].AnswersRight);
    }

    /// <summary>This month as the measure's own clock gives it, since <see cref="LlmMeasure"/> runs on the system's.</summary>
    private static string LlmMeasureMonth() => DateTime.Now.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
