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

    /// <summary>A fixed query for each line that needs <c>query</c>, by its words.</summary>
    private static readonly Dictionary<string, string> Reference = new(StringComparer.Ordinal)
    {
        ["what do bounties in the Cutlass earn per hour"] = "SELECT pooled_rate(profit_auec, hours) AS rate_per_hour FROM runs WHERE activity = 'contract' AND ship LIKE '%Cutlass%'",
        ["which faction pays best in the Cutlass"] = "SELECT faction, pooled_rate(profit_auec, hours) AS rate_per_hour FROM runs WHERE ship LIKE '%Cutlass%' AND faction IS NOT NULL GROUP BY faction ORDER BY rate_per_hour DESC LIMIT 1",
        ["what did Crusader Security pay me in the Cutlass this month"] = $"SELECT sum(profit_auec) AS profit_auec FROM runs WHERE faction = 'Crusader Security' AND ship LIKE '%Cutlass%' AND month = '{ThisMonth}'",
        ["how many legs has the Cutlass flown this month"] = $"SELECT count(*) AS leg_count FROM legs WHERE ship LIKE '%Cutlass%' AND month = '{ThisMonth}'",
    };

    private static IReadOnlyList<MeasuredUtterance> MeasureSet() =>
        LlmMeasure.ReadSet(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", "llm-measure-set.txt")));

    public static TheoryData<string> QueryLines() => [.. MeasureSet().Where(u => u.Expected.Contains(LlmTools.Query)).Select(u => u.Words)];

    [Theory]
    [MemberData(nameof(QueryLines))]
    public void EveryQueryLine_IsAnsweredByTheStore_WithWhatItExpects(string words)
    {
        var utterance = MeasureSet().Single(u => u.Words == words);
        Assert.True(Reference.TryGetValue(words, out var sql), $"no fixed query for \"{words}\"");
        Assert.NotEmpty(utterance.ExpectedWords);

        var run = _store.Tool.Run(sql);

        Assert.Null(run.Refused);
        using var json = System.Text.Json.JsonDocument.Parse(run.Json);
        var result = string.Join(" | ", json.RootElement.GetProperty("rows").EnumerateArray().SelectMany(r => r.EnumerateArray()).Select(v => v.GetString()));
        Assert.Empty(LlmMeasure.Missing(utterance.ExpectedWords, [result]));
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

    /// <summary>This month as the measure's own clock gives it, since <see cref="LlmMeasure"/> runs on the system's.</summary>
    private static string LlmMeasureMonth() => DateTime.Now.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
