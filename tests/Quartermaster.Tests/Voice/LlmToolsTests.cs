using System.Text;
using System.Text.Json;
using Quartermaster.Voice.Llm;
using Quartermaster.Voice.Phrases;

namespace Quartermaster.Tests.Voice;

public sealed class LlmToolsTests
{
    /// <summary>The case <see cref="LlmTools.Parse"/> gives, unwrapped from the union: the query, the action, or the refusal.</summary>
    internal static object Parse(string id, string name, JsonElement input) => LlmTools.Parse(id, name, input).Value!;

    [Fact]
    public void All_IsQueryAndGameActionAlone()
    {
        Assert.Equal([LlmTools.Query, LlmTools.GameAction], LlmTools.All.Select(t => t.Name));
        Assert.Same(LlmTools.QueryTool, LlmTools.All[0]);
        Assert.Same(LlmTools.GameActionTool, LlmTools.All[1]);
    }

    [Theory]
    [InlineData("delete_ledger", "{}")]
    [InlineData("earnings", """{"period": "this_month", "by": "activity"}""")]
    [InlineData("where_is", """{"place": "Lorville"}""")]
    [InlineData("nearest", """{"services": ["vehicle_services"]}""")]
    [InlineData("distance", """{"to": "Shepherd's Rest"}""")]
    [InlineData("places_at", """{"body": "Hurston"}""")]
    [InlineData("where_am_i", "{}")]
    [InlineData("hydrogen_at_this_burn", "{}")]
    [InlineData("player_status", "{}")]
    [InlineData("ship_status", "{}")]
    public void Parse_AToolThatLeftOrNeverWas_IsRefusedAsNoSuchTool(string name, string input) =>
        Assert.Equal("no such tool", Assert.IsType<RefusedCall>(Parse("toolu_1", name, Json(input))).Reason);

    [Theory]
    [InlineData(LlmTools.Query, "{}")]
    [InlineData(LlmTools.Query, """{"sql": ""}""")]
    [InlineData(LlmTools.Query, """{"sql": 4}""")]
    [InlineData(LlmTools.Query, """{"sql": "SELECT ship FROM runs", "limit": 3}""")]
    [InlineData(LlmTools.GameAction, """{"action": "fire_all_weapons"}""")]
    [InlineData(LlmTools.GameAction, """{"action": "eject", "now": true}""")]
    public void Parse_AnInputTheSchemaRefuses_RunsNothing(string name, string input) =>
        Assert.IsType<RefusedCall>(Parse("toolu_1", name, Json(input)));

    [Fact]
    public void Parse_AQuerysSql_IsTakenUpToItsBound()
    {
        var sql = "SELECT ship FROM runs WHERE ship = '" + new string('x', StoreQueryTool.MostSqlCharacters - 37) + "'";
        Assert.Equal(StoreQueryTool.MostSqlCharacters, sql.Length);

        Assert.Equal(sql, Assert.IsType<SqlQueryCall>(Parse("toolu_1", LlmTools.Query, Json(JsonSerializer.Serialize(new Dictionary<string, string> { ["sql"] = sql })))).Sql);
        Assert.IsType<RefusedCall>(Parse("toolu_1", LlmTools.Query, Json(JsonSerializer.Serialize(new Dictionary<string, string> { ["sql"] = sql + " " }))));
    }

    /// <summary>
    /// Each tool the request lists parses to a case of its own, never another tool's nor a refusal, so that a tool added
    /// to <see cref="LlmTools.All"/> without its case is caught (#246).
    /// </summary>
    [Fact]
    public void Parse_EachToolOfAll_GivesItsOwnCase()
    {
        var inputs = new Dictionary<string, (string Input, Type Case)>
        {
            [LlmTools.GameAction] = ($$"""{"action": "{{Quartermaster.Voice.Phrases.PhraseTable.Commands[0].Name}}"}""", typeof(GameActionCall)),
            [LlmTools.Query] = ("""{"sql": "SELECT ship FROM runs"}""", typeof(SqlQueryCall)),
        };

        Assert.Equal(LlmTools.All.Select(t => t.Name).Order(StringComparer.Ordinal), inputs.Keys.Order(StringComparer.Ordinal));
        Assert.All(LlmTools.All, tool =>
        {
            var call = LlmTools.Parse("toolu_1", tool.Name, Json(inputs[tool.Name].Input));
            Assert.IsType(inputs[tool.Name].Case, call.Value);
            Assert.Equal(tool.Name, call.Checked.Name);
        });
    }

    [Fact]
    public void Parse_AToolNoQueryHas_IsRefused() =>
        Assert.IsType<RefusedCall>(Parse("toolu_1", "drop_tables", Json("{}")));

    [Fact]
    public void Services_AreTheStoresServices() =>
        Assert.Equal(Quartermaster.Places.Services.All, LlmTools.Services);

    [Fact]
    public void Activities_AreTheLedgersActivities() =>
        Assert.Equal(Quartermaster.Ledger.Activities.All, LlmTools.Activities);

    [Fact]
    public void EachToolsSchema_IsJson()
    {
        foreach (var tool in LlmTools.All)
        {
            using var schema = JsonDocument.Parse(tool.InputSchema);
            Assert.Equal("object", schema.RootElement.GetProperty("type").GetString());
        }
    }

    [Theory]
    [InlineData(12_437, "12,400")]
    [InlineData(845, "845")]
    [InlineData(20_666.6, "20,700")]
    [InlineData(-1_234, "-1,230")]
    [InlineData(0, "0")]
    [InlineData(7.4, "7")]
    [InlineData(1_995_000, "2,000,000")]
    public void Aeuc_RoundsToThreeSignificantFigures(double amount, string spoken) =>
        Assert.Equal(spoken, Figures.Aeuc(amount));

    [Theory]
    [InlineData(780_000, "780 km")]
    [InlineData(1_234_000, "1,200 km")]
    [InlineData(15_678_000, "16,000 km")]
    [InlineData(99_600, "100 km")]
    [InlineData(350, "0.35 km")]
    [InlineData(1.2e9, "1.2 million km")]
    [InlineData(2.46e10, "25 million km")]
    [InlineData(0, "0 km")]
    public void Kilometres_ADistance_IsTwoSignificantFigures(double metres, string spoken) =>
        Assert.Equal(spoken, Figures.Kilometres(metres));

    [Fact]
    public void HoursAndShares_AreRoundedAsSpoken()
    {
        Assert.Equal("0.6", Figures.Hours(0.6333));
        Assert.Equal("2.0", Figures.Hours(1.96));
        Assert.Equal("12%", Figures.Share(0.1249));
        Assert.Equal("-12%", Figures.Share(-0.12));
        Assert.Equal("0%", Figures.Share(-0.004));
        Assert.Equal("0.0", Figures.Hours(-0.04));
    }

    [Fact]
    public void EveryTool_SaysWhenToCallIt_AndEveryParameterHasADescription()
    {
        foreach (var tool in LlmTools.All)
        {
            Assert.StartsWith("Call ", tool.Description, StringComparison.Ordinal);
            foreach (var parameter in Json(tool.InputSchema).GetProperty("properties").EnumerateObject())
            {
                Assert.True(parameter.Value.TryGetProperty("description", out var described) && described.GetString()!.Length > 0, $"{tool.Name}.{parameter.Name} has no description");
            }
        }
    }

    [Fact]
    public void GameAction_NamesTheActionsThatAreMisread()
    {
        var description = LlmTools.GameActionTool.Description;

        Assert.EndsWith("Chaff is noise: deploy_noise. Decoys are flares: launch_decoys. all_countermeasures fires decoys and noise together, only when the player asks for all countermeasures; flares and chaff asked for together are launch_decoys and deploy_noise. Gear in or up is retract_landing_gear. Asking the tower for a pad is request_landing. Blowing the ship up is self_destruct.", description, StringComparison.Ordinal);
        string[] actions = ["deploy_noise", "launch_decoys", "all_countermeasures", "retract_landing_gear", "request_landing", "self_destruct"];
        Assert.All(actions, action => Assert.Contains(PhraseTable.Commands, command => command.Name == action));
    }

    [Fact]
    public void TheSystemPrompt_HoldsNoRoutingOfAQuery() =>
        Assert.DoesNotContain("call " + LlmTools.Query, Answers.SystemPrompt, StringComparison.Ordinal);

    [Fact]
    public void TheQuerysDescription_GivesThePlacesAndTheReadings_AsViewsAndFunctions()
    {
        var description = LlmTools.QueryTool.Description;

        foreach (var named in new[] { "places(", "now(", "player_now(", "ship_now(", "warnings_now(", "place_named(", "distance_km(", "hydrogen_lasts" })
        {
            Assert.Contains(named, description, StringComparison.Ordinal);
        }
    }

    private static JsonElement Json(string text) => JsonElement.Parse(text);
}

public sealed class NumberCheckTests
{
    private readonly NumberCheck _check = new();

    public NumberCheckTests()
    {
        _check.AllowResult("""{"groups": [{"activity": "mining", "profit": "41,000", "hours": "2.5", "rate": "16,400"}], "total_runs": "3", "faction": "Area18 Guard"}""");
    }

    [Theory]
    [InlineData("Mining made 41,000 aUEC in 2.5 hours, 16,400 an hour.")]
    [InlineData("That was over 3 runs.")]
    [InlineData("You made forty one thousand aUEC over three runs.")]
    [InlineData("The best one was for Area18 Guard.")]
    [InlineData("Nothing else to report.")]
    public void Passes_ASentenceOfFiguresReturned(string sentence) =>
        Assert.True(_check.Passes(sentence));

    [Theory]
    [InlineData("Mining made 42,000 aUEC.")]
    [InlineData("That is about 16,000 an hour.")]
    [InlineData("You made twelve thousand aUEC.")]
    [InlineData("It was your fifth best month.")]
    [InlineData("Area18 paid 18 more.")]
    public void Fails_ASentenceWithANumberNoQueryGave(string sentence) =>
        Assert.False(_check.Passes(sentence));

    [Fact]
    public void Numbers_ReadsWordsAndDigits()
    {
        Assert.Equal([12_400m, 0.6m], NumberCheck.Numbers("twelve thousand four hundred, then zero point six"));
        Assert.Equal([1_005m], NumberCheck.Numbers("1,005"));
        Assert.Empty(NumberCheck.Numbers("the best one"));
    }

    [Theory]
    [InlineData("one hundred and three", new[] { 103 })]
    [InlineData("two thousand and five", new[] { 2_005 })]
    [InlineData("two thousand and twenty six", new[] { 2_026 })]
    [InlineData("five and three", new[] { 5, 3 })]
    [InlineData("one hundred and three and five", new[] { 103, 5 })]
    [InlineData("twenty and thirty", new[] { 20, 30 })]
    [InlineData("five and one", new[] { 5, 1 })]
    [InlineData("two hundred, and five", new[] { 200, 5 })]
    [InlineData("you and one other", new int[0])]
    public void Numbers_JoinsAndOnlyAfterAScale(string text, int[] numbers) =>
        Assert.Equal(numbers.Select(n => (decimal)n), NumberCheck.Numbers(text));

    [Fact]
    public void Passes_TwoCountsJoinedByAnd()
    {
        var check = new NumberCheck();
        check.AllowValues(["5", "3", "1"]);

        Assert.True(check.Passes("Contracts and mining rest on five and three runs, and trade on just one, so the trade figure is thin."));
        Assert.False(check.Passes("Mining made five and seven contracts."));
    }

    [Fact]
    public void Fails_AOneAfterACountAndAndNoQueryGave()
    {
        var check = new NumberCheck();
        check.AllowValues(["5"]);

        Assert.False(check.Passes("Mining made five and one contracts."));
    }

    [Theory]
    [InlineData("You made １２,４００ aUEC on ２０２６-１１-２８.")]
    [InlineData("You made ١٢٤٠٠ aUEC on ٢٠٢٦-١١-٢٨.")]
    public void Numbers_AUnicodeDigit_IsReadAsNoFigure(string text)
    {
        Assert.Empty(NumberCheck.Numbers(text));
        Assert.True(new NumberCheck().Passes(text));
    }

    [Theory]
    [InlineData("about half the tank", 0.5)]
    [InlineData("three quarters of it", 0.75)]
    [InlineData("a quarter of an hour", 0.25)]
    [InlineData("twice what salvage made", 2)]
    [InlineData("double the fuel", 2)]
    [InlineData("a couple of runs", 2)]
    [InlineData("triple the profit", 3)]
    [InlineData("a dozen runs", 12)]
    [InlineData("two dozen runs", 24)]
    [InlineData("your thirteenth visit", 13)]
    [InlineData("the nineteenth run", 19)]
    [InlineData("your thirtieth visit", 30)]
    [InlineData("the twenty-third stop", 23)]
    [InlineData("the ninetieth", 90)]
    [InlineData("the hundredth run", 100)]
    [InlineData("the thousandth contract", 1_000)]
    public void Numbers_ReadsFractionsMultiplesAndOrdinals(string text, double number) =>
        Assert.Equal([(decimal)number], NumberCheck.Numbers(text));

    [Fact]
    public void Fails_AFractionOrAMultipleNoQueryGave()
    {
        var check = new NumberCheck();
        check.AllowResult("""{"left_after_median": "48%", "visits": "13"}""");

        Assert.False(check.Passes("About half the tank is left."));
        Assert.False(check.Passes("That is twice what salvage made."));
        Assert.False(check.Passes("A dozen runs this week."));
        Assert.True(check.Passes("Your thirteenth visit."));

        check.AllowResult("""{"hours": "0.5"}""");
        Assert.True(check.Passes("It took half an hour."));
    }

    [Fact]
    public void Passes_TheMiddleHalfOfARoutesLegs_OnlyWhereTheResultWordsTheSpread()
    {
        const string Sentence = "The run from Everus Harbor to Lorville usually takes about 12% of the tank in hydrogen, with the middle half of the legs falling between 10% and 14%.";
        const string Columns = """{"columns": ["usual_hydrogen_share", "low_hydrogen_share", "high_hydrogen_share"], "rows": [["12%", "10%", "14%"]], "count": "1"}""";

        var check = new NumberCheck();
        check.AllowResult(Columns.Replace("}", $", \"middle_half\": \"{StoreQueryTool.MiddleHalf}\"}}", StringComparison.Ordinal));
        Assert.True(check.Passes(Sentence));

        var unworded = new NumberCheck();
        unworded.AllowResult(Columns);
        Assert.Equal(new FailedFigure("half", FigureKind.FractionOrMultiple), unworded.FirstFailure(Sentence));
    }

    [Fact]
    public void Numbers_ReadsASignWithTheNumber()
    {
        Assert.Equal([-12m, -3_400m, -1_230m], NumberCheck.Numbers("-12%, −3,400 and -1,230 aUEC"));
        Assert.Equal([-12m, -3_400m], NumberCheck.Numbers("minus 12%, then negative 3,400"));
        Assert.Equal([-12m, -1m], NumberCheck.Numbers("minus twelve percent, Negative one"));
        Assert.Equal([2m], NumberCheck.Numbers("on 2026-11-28 at tier-2"));
        Assert.Equal([12m, 5m], NumberCheck.Numbers("12 - 5"));
        Assert.Equal([0m], NumberCheck.Numbers("-0%"));
    }

    [Fact]
    public void Fails_ASentenceThatDropsTheSign()
    {
        var check = new NumberCheck();
        check.AllowResult("""{"left_after_median": "-12%", "profit": "-3,400"}""");

        Assert.False(check.Passes("You'll have 12% left."));
        Assert.False(check.Passes("A profit of 3,400 aUEC."));
        Assert.True(check.Passes("You'd have -12% left, so the tank would run dry."));
        Assert.True(check.Passes("That leaves minus 12 percent, a loss of minus three thousand four hundred."));
    }

    [Fact]
    public void ReadsADateAsOneFigure_AllowedOnlyWhereTodayACallOrAResultGaveIt()
    {
        var check = new NumberCheck();
        check.AllowToday(new DateOnly(2026, 11, 30));
        check.AllowInputs(new SqlQueryCall("id", "SELECT profit_auec FROM runs WHERE month = '2026-10' LIMIT 3"));
        check.AllowResult("""{"date": "2026-11-28", "period": "this_month (2026-11)"}""");

        Assert.True(check.Passes("Today is 2026-11-30, in 2026-11."));
        Assert.True(check.Passes("In 2026-10, over 3 runs, and on 2026-11-28."));
        Assert.False(check.Passes("On 2026-11-29."));
        Assert.False(check.Passes("On the 30th."));
        Assert.False(check.Passes("You made 28 aUEC."));
        Assert.False(check.Passes("On 2026-09."));
    }

    [Fact]
    public void Fails_ASentenceThatAddsASign()
    {
        var check = new NumberCheck();
        check.AllowResult("""{"left_after_median": "12%"}""");

        Assert.False(check.Passes("You'd have -12% left."));
        Assert.False(check.Passes("You'd have minus twelve percent left."));
    }

    [Fact]
    public void FirstFailure_NamesTheFirstNumberOrDateThatFails_AsWritten()
    {
        var check = new NumberCheck();
        check.AllowToday(new DateOnly(2026, 11, 30));
        check.AllowResult("""{"used_median": "12%", "profit": "41,000"}""");

        Assert.Null(check.FirstFailure("It uses 12%, and made 41,000 on 2026-11-30."));
        Assert.Equal("48%", check.FirstFailure("It uses 12%, leaving 48%, then 7%.")?.Written);
        Assert.Equal("twelve thousand", check.FirstFailure("It made 41,000, twelve thousand an hour, and 7 more.")?.Written);
        Assert.Equal("minus three", check.FirstFailure("That leaves minus three percent.")?.Written);
        Assert.Equal("2026-11-29", check.FirstFailure("On 2026-11-29 it made 9.")?.Written);
        Assert.Equal("5", check.FirstFailure("It made 5 runs on 2026-11-29.")?.Written);
    }

    [Theory]
    [InlineData("It leaves 48%.", FigureKind.Digits)]
    [InlineData("That is -3,400.", FigureKind.Digits)]
    [InlineData("That is twelve thousand an hour.", FigureKind.Words)]
    [InlineData("That leaves minus three percent.", FigureKind.Words)]
    [InlineData("It was your third run.", FigureKind.Ordinal)]
    [InlineData("It was your twenty-third run.", FigureKind.Ordinal)]
    [InlineData("It was the hundredth jump.", FigureKind.Ordinal)]
    [InlineData("About half the tank.", FigureKind.FractionOrMultiple)]
    [InlineData("About three quarters of the tank.", FigureKind.FractionOrMultiple)]
    [InlineData("That is twice what salvage made.", FigureKind.FractionOrMultiple)]
    [InlineData("It made double that.", FigureKind.FractionOrMultiple)]
    [InlineData("A couple of runs.", FigureKind.FractionOrMultiple)]
    [InlineData("A dozen runs.", FigureKind.FractionOrMultiple)]
    [InlineData("Two dozen runs.", FigureKind.FractionOrMultiple)]
    [InlineData("On 2026-11-29 it made more.", FigureKind.DateOrMonth)]
    [InlineData("In 2026-10 it made more.", FigureKind.DateOrMonth)]
    public void FirstFailure_GivesTheKindOfTheFigure_FromHowItWasRead(string sentence, FigureKind kind)
    {
        var check = new NumberCheck();
        check.AllowToday(new DateOnly(2026, 11, 30));

        Assert.Equal(kind, check.FirstFailure(sentence)?.Kind);
    }
}

public sealed class MessagesClientTests
{
    [Fact]
    public void Write_SendsTheRequestAsTheApiTakesIt()
    {
        var request = new LlmRequest(
            LlmModels.Exchange,
            1024,
            "system",
            LlmTools.All,
            [
                new("user", [new TextBlock("what did I make")]),
                new("assistant", [new ToolUseBlock("toolu_1", "where_am_i", JsonElement.Parse("{}"))]),
                new("user", [new ToolResultBlock("toolu_1", """{"error":"x"}"""u8.ToArray(), true)]),
            ],
            ToolChoiceNone: true);

        using var json = JsonDocument.Parse(MessagesClient.Write(request));
        var root = json.RootElement;

        Assert.Equal("claude-haiku-5-5", root.GetProperty("model").GetString());
        Assert.Equal(1024, root.GetProperty("max_tokens").GetInt32());
        Assert.False(root.TryGetProperty("temperature", out _));
        Assert.Equal("disabled", root.GetProperty("thinking").GetProperty("type").GetString());
        Assert.True(root.GetProperty("stream").GetBoolean());
        Assert.Equal("none", root.GetProperty("tool_choice").GetProperty("type").GetString());
        Assert.Equal(LlmTools.All.Count, root.GetProperty("tools").GetArrayLength());
        var result = root.GetProperty("messages")[2].GetProperty("content")[0];
        Assert.Equal(("tool_result", "toolu_1", true), (result.GetProperty("type").GetString(), result.GetProperty("tool_use_id").GetString(), result.GetProperty("is_error").GetBoolean()));
    }

    [Fact]
    public void Write_PutsTheOneCacheBreakpointAfterTheSystemPrompt_AfterTheTools()
    {
        var request = new LlmRequest(LlmModels.Exchange, 1024, Answers.SystemPrompt, LlmTools.All, [new("user", [new TextBlock("Today is 2026-12-01.")])], ToolChoiceNone: false);

        var written = Encoding.UTF8.GetString(MessagesClient.Write(request).Span);
        using var json = JsonDocument.Parse(written);
        var system = Assert.Single(json.RootElement.GetProperty("system").EnumerateArray());

        Assert.Equal(("text", Answers.SystemPrompt), (system.GetProperty("type").GetString(), system.GetProperty("text").GetString()));
        Assert.Equal("ephemeral", system.GetProperty("cache_control").GetProperty("type").GetString());
        Assert.Equal(1, written.Split("cache_control").Length - 1);
        Assert.DoesNotContain(json.RootElement.GetProperty("tools").EnumerateArray(), t => t.TryGetProperty("cache_control", out _));
        Assert.DoesNotContain("2026-12-01", system.GetProperty("text").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(LlmThinking.Off, "disabled", null)]
    [InlineData(LlmThinking.AdaptiveLow, "adaptive", "low")]
    public void Write_SendsTheThinkingAsked(LlmThinking thinking, string type, string? effort)
    {
        var request = new LlmRequest(LlmModels.Exchange, 1024, "system", LlmTools.All, [new("user", [new TextBlock("will I make it")])], ToolChoiceNone: false, thinking);

        using var json = JsonDocument.Parse(MessagesClient.Write(request));
        var root = json.RootElement;

        Assert.Equal(type, root.GetProperty("thinking").GetProperty("type").GetString());
        Assert.Equal(effort, root.TryGetProperty("output_config", out var config) ? config.GetProperty("effort").GetString() : null);
    }

    [Fact]
    public async Task ThinkingBlocks_AreReadAndSentBackUnchanged()
    {
        var events = string.Join("\n",
            Event("""{"type":"message_start","message":{"usage":{"input_tokens":40}}}"""),
            Event("""{"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":"","signature":""}}"""),
            Event("""{"type":"content_block_delta","index":0,"delta":{"type":"signature_delta","signature":"c2lnbmF0dXJl"}}"""),
            Event("""{"type":"content_block_start","index":1,"content_block":{"type":"redacted_thinking","data":"ZW5jcnlwdGVk"}}"""),
            Event("""{"type":"content_block_start","index":2,"content_block":{"type":"tool_use","id":"toolu_1","name":"where_am_i","input":{}}}"""),
            Event("""{"type":"message_delta","delta":{"stop_reason":"tool_use"},"usage":{"output_tokens":20}}"""),
            Event("""{"type":"message_stop"}"""));
        var streamed = new StringBuilder();

        var response = await MessagesClient.ReadEventsAsync(new MemoryStream(Encoding.UTF8.GetBytes(events)), piece => streamed.Append(piece), TestContext.Current.CancellationToken);
        var request = new LlmRequest(LlmModels.Exchange, 1024, "system", LlmTools.All, [new("user", [new TextBlock("will I make it")]), new("assistant", response.Content)], ToolChoiceNone: false, LlmThinking.AdaptiveLow);
        using var json = JsonDocument.Parse(MessagesClient.Write(request));
        var sent = json.RootElement.GetProperty("messages")[1].GetProperty("content");

        Assert.Empty(streamed.ToString());
        Assert.Equal(new ThinkingBlock("", "c2lnbmF0dXJl"), response.Content[0]);
        Assert.Equal(new RedactedThinkingBlock("ZW5jcnlwdGVk"), response.Content[1]);
        Assert.Equal(("thinking", "", "c2lnbmF0dXJl"), (sent[0].GetProperty("type").GetString(), sent[0].GetProperty("thinking").GetString(), sent[0].GetProperty("signature").GetString()));
        Assert.Equal(("redacted_thinking", "ZW5jcnlwdGVk"), (sent[1].GetProperty("type").GetString(), sent[1].GetProperty("data").GetString()));
        Assert.Equal("tool_use", sent[2].GetProperty("type").GetString());
    }

    [Fact]
    public async Task ReadEvents_GivesTheCacheCounts()
    {
        var events = string.Join("\n",
            Event("""{"type":"message_start","message":{"usage":{"input_tokens":40,"cache_read_input_tokens":3100,"cache_creation_input_tokens":0}}}"""),
            Event("""{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}"""),
            Event("""{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Yes."}}"""),
            Event("""{"type":"message_delta","delta":{"stop_reason":"end_turn"},"usage":{"output_tokens":3}}"""),
            Event("""{"type":"message_stop"}"""));

        var response = await MessagesClient.ReadEventsAsync(new MemoryStream(Encoding.UTF8.GetBytes(events)), null, TestContext.Current.CancellationToken);

        Assert.Equal((40, 3100, 0, 3), (response.InputTokens, response.CacheReadTokens, response.CacheWriteTokens, response.OutputTokens));
    }

    [Fact]
    public async Task ReadEvents_BuildsTextAndToolUses_AndStreamsTheText()
    {
        var events = string.Join("\n",
            Event("""{"type":"message_start","message":{"usage":{"input_tokens":120}}}"""),
            Event("""{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}"""),
            Event("""{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Mining made "}}"""),
            Event("""{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"41,000."}}"""),
            Event("""{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"toolu_9","name":"where_am_i","input":{}}}"""),
            Event("""{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{\"period\": \"all\","}}"""),
            Event("""{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":" \"by\": \"ship\"}"}}"""),
            Event("""{"type":"message_delta","delta":{"stop_reason":"tool_use"},"usage":{"output_tokens":30}}"""),
            Event("""{"type":"message_stop"}"""));
        var streamed = new StringBuilder();

        var response = await MessagesClient.ReadEventsAsync(new MemoryStream(Encoding.UTF8.GetBytes(events)), piece => streamed.Append(piece), TestContext.Current.CancellationToken);

        Assert.Equal("Mining made 41,000.", streamed.ToString());
        Assert.Equal(("tool_use", 120, 30), (response.StopReason, response.InputTokens, response.OutputTokens));
        var use = Assert.IsType<ToolUseBlock>(response.Content[1].Value);
        Assert.Equal("ship", use.Input.GetProperty("by").GetString());
    }

    [Fact]
    public async Task ReadEvents_AResponseLargerThanTheBound_IsRefused()
    {
        var huge = Event($$"""{"type":"ping","padding":"{{new string('x', MessagesClient.LargestResponse)}}"}""");

        var e = await Assert.ThrowsAsync<LlmException>(() => MessagesClient.ReadEventsAsync(new MemoryStream(Encoding.UTF8.GetBytes(huge)), null, TestContext.Current.CancellationToken));

        Assert.Equal(LlmFailure.TooLarge, e.Failure);
    }

    [Theory]
    [InlineData(401, LlmFailure.KeyRefused)]
    [InlineData(403, LlmFailure.KeyRefused)]
    [InlineData(429, LlmFailure.Failed)]
    [InlineData(529, LlmFailure.Failed)]
    public async Task Send_AStatusThatFails_EndsTheExchange(int status, LlmFailure failure)
    {
        var handler = new FakeHandler(status);
        using var client = new MessagesClient(handler);

        var e = await Assert.ThrowsAsync<LlmException>(() => client.SendAsync(Request(), "sk-ant-MARKERkey", null, TestContext.Current.CancellationToken));

        Assert.Equal(failure, e.Failure);
        Assert.Equal(1, handler.Calls);
        Assert.DoesNotContain("MARKER", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Send_GoesToTheNamedHostWithTheKeyAndVersion()
    {
        var handler = new FakeHandler(200, Event("""{"type":"message_stop"}"""));
        using var client = new MessagesClient(handler);

        await client.SendAsync(Request(), "sk-ant-key", null, TestContext.Current.CancellationToken);

        Assert.Equal(MessagesClient.Endpoint, handler.Uri);
        Assert.Equal(("sk-ant-key", MessagesClient.ApiVersion), (handler.Key, handler.Version));
    }

    [Fact]
    public async Task Send_ARequestOverTheBound_IsNotSent()
    {
        var handler = new FakeHandler(200);
        using var client = new MessagesClient(handler);
        var request = Request() with { Messages = [new("user", [new TextBlock(new string('x', MessagesClient.LargestRequest))])] };

        var e = await Assert.ThrowsAsync<LlmException>(() => client.SendAsync(request, "k", null, TestContext.Current.CancellationToken));

        Assert.Equal(LlmFailure.TooLarge, e.Failure);
        Assert.Equal(0, handler.Calls);
    }

    private static LlmRequest Request() => new(LlmModels.Exchange, 1024, "system", LlmTools.All, [new("user", [new TextBlock("hello")])], false);

    private static string Event(string data) => $"event: x\ndata: {data}\n";

    private sealed class FakeHandler(int status, string body = "") : HttpMessageHandler
    {
        public int Calls { get; private set; }

        public Uri? Uri { get; private set; }

        public string? Key { get; private set; }

        public string? Version { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Uri = request.RequestUri;
            Key = request.Headers.GetValues("x-api-key").Single();
            Version = request.Headers.GetValues("anthropic-version").Single();
            return Task.FromResult(new HttpResponseMessage((System.Net.HttpStatusCode)status) { Content = new StringContent(body) });
        }
    }
}
