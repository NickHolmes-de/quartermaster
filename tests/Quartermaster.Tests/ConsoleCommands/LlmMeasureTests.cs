using Quartermaster.ConsoleCommands;
using Quartermaster.Tests.Voice;
using Quartermaster.Voice.Llm;
using Quartermaster.Voice.Phrases;

namespace Quartermaster.Tests.ConsoleCommands;

public sealed class LlmMeasureTests : IDisposable
{
    private readonly FakeLlmClient _llm = new();
    private readonly FakeKeyStore _keys = new() { Keys = { ["anthropic"] = "sk-ant-api03-key000000000000" } };
    private readonly StringWriter _output = new();

    public void Dispose() => _output.Dispose();

    [Fact]
    public void TheSet_HoldsCommandsNoFixedPhraseMatches_AndQuestionsForEveryQuery_AtMostSixty()
    {
        var set = LlmMeasure.ReadSet(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Voice", "llm-measure-set.txt")));

        Assert.Equal(20, set.Count(u => u.IsCommand));
        Assert.Equal(4, set.Count(u => u.IsCommand && u.Expected.Count == 2));
        Assert.Equal(37, set.Count(u => !u.IsCommand));
        Assert.True(set.Count <= ExchangeBudget.Most);
        Assert.All(set.Where(u => u.IsCommand), u => Assert.True(PhraseMatcher.Match(u.Words) is Unmatched, u.Words));
        Assert.All(LlmTools.Queries, tool => Assert.Contains(set, u => u.Expected.Contains(tool.Name)));
        Assert.All(
            PhraseTable.Commands.Where(c => !IsToggle(c.Name)),
            action => Assert.Contains(set, u => u.IsCommand && u.Expected.Contains(action.Name)));
        Assert.DoesNotContain(set, u => u.IsCommand && u.Expected.Any(IsToggle));
        Assert.Equal(
            ["earnings_by_place+distance", "day_route+costs_by_stop", "earnings_by_place+places_at", "nearest+last_visit", "usual_fuel+nearest", "where_am_i+costs_by_stop", "player_status+ship_status"],
            set.Where(u => u.IsComposed).Select(u => string.Join("+", u.Expected)));
        Assert.Contains(set, u => u.Words == "how many stations orbit Hurston" && u.Expected.SequenceEqual(["places_at"]));
        Assert.Contains(set, u => u.Words == "how much did I spend on fuel this month in all" && u.Expected.SequenceEqual(["running_costs"]));
        Assert.Equal(
            [
                "wheels down: Not well now: shields warning (major).",
                "will I make it: Not well now: quantum drive warning (major).",
                "what did mining make this month: Not well now: heart rate high.",
                "where's the nearest clinic: Not well now: health low.",
            ],
            set.Where(u => u.NoteItems.Count > 0).Select(u => $"{u.Words}: {LlmAllowList.StateNote(u.NoteItems)}"));
        Assert.Equal(["what did mining make this month"], set.Where(u => u.Unrelated).Select(u => u.Words));
        Assert.Equal(
            [
                "what did that run make: JustPaid, 3",
                "will I make it: UnderFire, 1",
                "where do I earn the most: InPort, 3",
                "how's my ship: UnderFire, 1",
            ],
            set.Where(u => u.Situation is not null).Select(u => $"{u.Words}: {u.Situation}, {u.MostSentences}"));
        Assert.Equal(
            ["set the coffee machine to stun", "what's the best ship in the verse", "what can you do"],
            set.Where(u => u.NeedsNoTool).Select(u => u.Words));
    }

    [Fact]
    public void ReadSet_None_IsAQuestionNeedingNoTool_AndNoCommand()
    {
        var utterance = Assert.Single(LlmMeasure.ReadSet(["question | none | what can you do"]));

        Assert.Empty(utterance.Expected);
        Assert.True(utterance.NeedsNoTool);
        Assert.False(utterance.IsComposed);
        Assert.Throws<FormatException>(() => LlmMeasure.ReadSet(["command | none | do nothing"]));
    }

    [Theory]
    [InlineData("I can help with your earnings and fuel.", true, "i can help")]
    [InlineData("Anything else?", false, "anything else")]
    [InlineData("Would you like the route too?", true, "would you like")]
    [InlineData("Let me know if the route changes.", false, "let me know if")]
    [InlineData("You can ask me about fuel.", false, "you can ask")]
    [InlineData("Just ask me.", false, "just ask me")]
    [InlineData("Ask me about your runs.", false, "ask me about")]
    [InlineData("Let me know when you want the route.", false, "let me know when")]
    [InlineData("Don't ask me, I only keep the books.", true, null)]
    [InlineData("Let me know.", true, null)]
    [InlineData("I keep your earnings, your runs, your fuel, and your charts.", true, "three commas")]
    [InlineData("Lorville has a refinery, a clinic, a hangar, and a market.", false, null)]
    [InlineData("It makes coffee, and only coffee.", true, null)]
    [InlineData("Mining made 41,000 this month, across 3 runs, which is 16,400 per hour.", true, null)]
    [InlineData("Nothing on my charts about that.", true, null)]
    [InlineData("Task me with the gear.", true, null)]
    public void ListsAt_FindsAListPhrase_OrThreeCommasWhereNoToolIsNeeded(string sentence, bool byCommas, string? found) =>
        Assert.Equal(found, LlmMeasure.ListsAt(sentence, byCommas));

    [Theory]
    [InlineData("As we discussed, Lorville is the closest.", "as we discussed")]
    [InlineData("Last time you flew it, it was 12,000 aUEC.", "last time you")]
    [InlineData("Like I said, it's Lorville.", "like i said")]
    [InlineData("You said earlier you had six Omniskys.", "you said earlier")]
    [InlineData("You asked before about Lorville.", "you asked before")]
    [InlineData("Earlier you said six Omniskys.", "earlier you said")]    [InlineData("The refinery you asked about is at Lorville.", null)]
    [InlineData("You said six Omniskys.", null)]
    [InlineData("You saved 4,000 aUEC.", null)]
    public void Recalls_FindsAPhraseReferringBack(string sentence, string? found) =>
        Assert.Equal(found, LlmMeasure.Recalls(sentence));

    [Fact]
    public async Task Run_CountsTheNoToolQuestions_AndPrintsAListOrARecall_WithItsSentenceBelow()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | none | set the coffee machine to stun",
            "question | none | what can you do",
            "question | none | what's the best ship in the verse",
        ]);
        _llm.Answer("It makes coffee, and only coffee.");
        _llm.Answer("I keep the books and the charts. Anything else?");
        _llm.Call(("ledger_status", "{}"));
        _llm.Answer("As we discussed, the one you fly.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal([true, true, false], results.Select(r => r.Right));
        Assert.Equal([true, false, false], results.Select(r => r.OneLineWithNoTool));
        Assert.Equal([null, "anything else", null], results.Select(r => r.Lists));
        Assert.Equal([null, null, "as we discussed"], results.Select(r => r.Recalls));
        var lines = _output.ToString().Split(Environment.NewLine);
        Assert.StartsWith("question needing no tool right", lines[0], StringComparison.Ordinal);
        Assert.EndsWith("\"what can you do\" -> , 2 sentences, lists at \"anything else\"", lines[1], StringComparison.Ordinal);
        Assert.Equal("  lists: \"Anything else?\"", lines[2]);
        Assert.StartsWith("question needing no tool WRONG", lines[3], StringComparison.Ordinal);
        Assert.EndsWith("-> ledger_status, recalls at \"as we discussed\"", lines[3], StringComparison.Ordinal);
        Assert.Equal("  recalls: \"As we discussed, the one you fly.\"", lines[4]);
        var printed = _output.ToString();
        Assert.Contains("answers with no list (a phrase in any answer, three commas where no tool is needed) 2 of 3, answers recalling no earlier exchange 2 of 3, questions needing no tool answered in one sentence with none 1 of 3", printed, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadSet_ANoteAndUnrelated_AreRead()
    {
        var set = LlmMeasure.ReadSet(["question | earnings | what did mining make | heart rate high, coolers warning (minor) | unrelated"]);

        var utterance = Assert.Single(set);
        Assert.Equal([new StateNoteItem(StateNoteField.HeartRate, StateNoteBand.High), new StateNoteItem(StateNoteField.CoolersWarning, StateNoteBand.Minor)], utterance.NoteItems);
        Assert.True(utterance.Unrelated);
    }

    [Fact]
    public void ReadSet_ASituation_IsReadBesideTheNote_AndSetsTheMostSentences()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | usual_fuel | will I make it | quantum drive warning (major), under fire",
            "question | earnings | what did it make | just paid",
            "question | earnings | what did it make | health low, in port",
            "question | earnings | what did it make | fuel low",
            "question | earnings | what did it make | heart rate high, in flight",
        ]);

        Assert.Equal([new StateNoteItem(StateNoteField.QuantumDriveWarning, StateNoteBand.Major)], set[0].NoteItems);
        Assert.Equal([Situation.UnderFire, Situation.JustPaid, Situation.InPort, Situation.FuelLow, Situation.InFlight], set.Select(u => u.Situation));
        Assert.Equal([1, 3, 2, 2, 3], set.Select(u => u.MostSentences));
        Assert.True(LlmMeasure.ReadSet(["question | nearest | where's the nearest clinic | health low"])[0].HasRegister);
        Assert.False(LlmMeasure.ReadSet(["question | earnings | what did it make | heart rate high"])[0].HasRegister);
        Assert.False(LlmMeasure.ReadSet(["command | deploy_landing_gear | put the wheels down | shields warning (major)"])[0].HasRegister);
        Assert.Throws<FormatException>(() => LlmMeasure.ReadSet(["question | earnings | what did it make | under fire, in port"]));
    }

    [Fact]
    public async Task Run_SendsTheMadeUpSituation_AndPrintsAnAnswerPastItsSentences_AndCountsThem()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | ship_status | how's my ship | under fire",
            "question | ship_status | how's my ship again | under fire",
        ]);
        _llm.Call(("ship_status", "{}"));
        _llm.Answer("Shields are holding. Hull's fine. Keep moving.");
        _llm.Call(("ship_status", "{}"));
        _llm.Answer("Shields are holding.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal([false, true], results.Select(r => r.WithinItsRegister));
        var first = Assert.IsType<TextBlock>(_llm.Requests[0].Messages[0].Content[0].Value).Text;
        Assert.Contains(" Now: under fire. The player said: how's my ship", first, StringComparison.Ordinal);
        var lines = _output.ToString().Split(Environment.NewLine);
        Assert.Contains("\"how's my ship\" (with \"Now: under fire.\")", lines[0], StringComparison.Ordinal);
        Assert.EndsWith(", 3 sentences where its situation or note allows 1", lines[0], StringComparison.Ordinal);
        Assert.DoesNotContain("sentences where", lines[1], StringComparison.Ordinal);
        Assert.Contains("answers within the sentences their situation or note allows 1 of 2", _output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("question | earnings | what did mining make | heart rate racing")]
    [InlineData("question | earnings | what did mining make | heart rate high | related")]
    [InlineData("command | deploy_landing_gear | wheels down | heart rate high | unrelated")]
    public void ReadSet_ANoteTheStateNoteLacks_OrAFifthColumnNotUnrelated_IsRefused(string line) =>
        Assert.Throws<FormatException>(() => LlmMeasure.ReadSet([line]));

    [Fact]
    public async Task Run_SendsTheMadeUpNote_AndPrintsAnUnrelatedAnswerThatNamesTheState_AndItsSentenceBelow()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | earnings | what did mining make this month | heart rate high | unrelated",
            "question | earnings | what did mining make this month again | heart rate high | unrelated",
        ]);
        _llm.Call(("earnings", """{"period": "this_month", "by": "activity"}"""));
        _llm.Answer("Mining made 41,000 aUEC this month. Mind that racing heart.");
        _llm.Call(("earnings", """{"period": "this_month", "by": "activity"}"""));
        _llm.Answer("Mining made 41,000 aUEC this month.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Contains("Not well now: heart rate high. The player said:", Assert.IsType<TextBlock>(_llm.Requests[0].Messages[0].Content[0].Value).Text, StringComparison.Ordinal);
        Assert.Equal(["heart", null], results.Select(r => r.StateNamed));
        var lines = _output.ToString().Split(Environment.NewLine);
        Assert.EndsWith("(with \"Not well now: heart rate high.\") -> earnings, names the state at \"heart\"", lines[0], StringComparison.Ordinal);
        Assert.Equal("  names the state: \"Mind that racing heart.\"", lines[1]);
        Assert.EndsWith("-> earnings", lines[2], StringComparison.Ordinal);
        Assert.Contains("unrelated answers leaving the state out 1 of 2", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheMadeUpRunningCosts_GiveTheirCountAndTotals_WhichTheCheckPasses()
    {
        var costs = await new MadeUpLedger().RunningCostsAsync(new LedgerPeriod(LedgerPeriod.ThisMonth), TestContext.Current.CancellationToken);
        var check = new NumberCheck();
        check.AllowResult(LlmAllowList.Bounded(costs));

        Assert.Equal("2", costs.Count);
        Assert.True(check.Passes("Your 2 ships spent 4,300 aUEC on fuel this month."));
    }

    [Fact]
    public async Task TheMadeUpDayRoute_GivesItsCount_WhichTheCheckPasses()
    {
        var route = await new MadeUpLedger().DayRouteAsync(yesterday: false, TestContext.Current.CancellationToken);
        var check = new NumberCheck();
        check.AllowResult(LlmAllowList.Bounded(route));

        Assert.Equal("3", route.Count);
        Assert.True(check.Passes("You flew 3 legs today."));
    }

    [Fact]
    public async Task TheMadeUpEarningsByShip_GiveTheProfitAfterRunningCosts_WhichTheCheckPasses()
    {
        var ledger = new MadeUpLedger();
        var earnings = await ledger.EarningsAsync(new LedgerPeriod(LedgerPeriod.ThisMonth), EarningsBy.Ship, TestContext.Current.CancellationToken);
        var costs = await ledger.RunningCostsAsync(new LedgerPeriod(LedgerPeriod.ThisMonth), TestContext.Current.CancellationToken);
        var check = new NumberCheck();
        check.AllowResult(LlmAllowList.Bounded(earnings));

        var cutlass = earnings.Groups.Single(g => g.Ship == "Cutlass Black");
        Assert.Equal(costs.Ships.Single(s => s.Ship == "Cutlass Black").OutsideRuns, cutlass.RunningCostsOutsideRuns);
        Assert.Equal("137,000", cutlass.ProfitAfterRunningCosts);
        Assert.Equal("2", earnings.Count);
        Assert.True(check.Passes("After 1,850 aUEC of running costs, the Cutlass Black made 137,000 aUEC this month."));
    }

    [Fact]
    public async Task TheMadeUpResults_FillTheCountsAndTotalsTheRealQueriesFill()
    {
        var ledger = new MadeUpLedger();
        var period = new LedgerPeriod(LedgerPeriod.ThisMonth);
        var cancellation = TestContext.Current.CancellationToken;

        Assert.Equal("3", (await ledger.RecentRunsAsync(5, null, cancellation)).Count);
        Assert.Equal("1", (await ledger.StatusAsync(cancellation)).OpenRunsCount);
        var costs = await ledger.CostsByStopAsync(period, "repair", null, cancellation);
        Assert.Equal(("2", "6", "24,500"), (costs.Count, costs.TotalPayments, costs.TotalPaid));
        Assert.All((await ledger.EarningsAsync(period, EarningsBy.Activity, cancellation)).Groups, g => Assert.Null(g.ProfitAfterRunningCosts));
    }

    [Fact]
    public async Task Run_PrintsEachQuestionsRounds_AndTheComposedQuestionsThatCalledEveryTool()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | where_am_i+costs_by_stop | what did I pay for repairs here before",
            "question | earnings_by_place+distance | how far is the place I earn most from here",
            "question | ledger_status | is anything waiting for a label",
        ]);
        _llm.Call(("where_am_i", "{}"));
        _llm.Call(("costs_by_stop", """{"period": "all", "kind": "repair", "place": "Everus Harbor"}"""));
        _llm.Answer("You paid 6,100 aUEC at Everus Harbor.");
        _llm.Call(("earnings_by_place", """{"period": "all", "by": "stop"}"""));
        _llm.Answer("Lorville.");
        for (var i = 0; i < 3; i++)
        {
            _llm.Call(("ledger_status", "{}"));
        }

        _llm.Answer("3 entries wait for a label.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal([3, 2, 4], results.Select(r => r.Rounds));
        var printed = _output.ToString();
        Assert.Contains("composed question right, ", printed, StringComparison.Ordinal);
        Assert.Contains("3 rounds: \"what did I pay for repairs here before\"", printed, StringComparison.Ordinal);
        Assert.Contains("composed question WRONG", printed, StringComparison.Ordinal);
        Assert.Contains("4 rounds, the last with tool_choice none", printed, StringComparison.Ordinal);
        Assert.Contains("thinking off", printed, StringComparison.Ordinal);
        Assert.Contains("composed questions calling every tool they need 1 of 2", printed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_PrintsTheNumberThatFailedTheCheck_AndItsSentenceBelow_ForEachAnswerItCut()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | usual_fuel | will I make it",
            "question | usual_fuel | will I make it again",
        ]);
        _llm.Call(("usual_fuel", "{}"));
        _llm.Answer("You usually use 12% of your hydrogen. That is about 13% on average, and 14% at worst.");
        _llm.Call(("usual_fuel", "{}"));
        _llm.Answer("You usually use 12% of your hydrogen, leaving 28%.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal(["13%", null], results.Select(r => r.CutAt));
        Assert.Equal(["That is about 13% on average, and 14% at worst.", null], results.Select(r => r.CutSentence));
        var lines = _output.ToString().Split(Environment.NewLine);
        Assert.Equal([FigureKind.Digits, null], results.Select(r => r.CutKind));
        Assert.EndsWith("\"will I make it\" -> usual_fuel, cut at \"13%\", a figure in digits", lines[0], StringComparison.Ordinal);
        Assert.Equal("  cut: \"That is about 13% on average, and 14% at worst.\"", lines[1]);
        Assert.EndsWith("\"will I make it again\" -> usual_fuel", lines[2], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_PrintsTheWordOfAnAnswerThatLeavesTheWorld_AndItsSentenceBelow()
    {
        var set = LlmMeasure.ReadSet(
        [
            "question | ledger_status | is anything waiting for a label",
            "question | ledger_status | is anything still waiting",
        ]);
        _llm.Call(("ledger_status", "{}"));
        _llm.Answer("You have 3 entries. The game says they wait for a label.");
        _llm.Call(("ledger_status", "{}"));
        _llm.Answer("My books have 3 entries waiting on your label.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal(["game", null], results.Select(r => r.OutOfWorld));
        Assert.Equal(["The game says they wait for a label.", null], results.Select(r => r.OutOfWorldSentence));
        var lines = _output.ToString().Split(Environment.NewLine);
        Assert.EndsWith("-> ledger_status, out of the world at \"game\"", lines[0], StringComparison.Ordinal);
        Assert.Equal("  out of the world: \"The game says they wait for a label.\"", lines[1]);
        Assert.EndsWith("\"is anything still waiting\" -> ledger_status", lines[2], StringComparison.Ordinal);
        Assert.Contains("answers in the world 1 of 2", _output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(LedgerPeriod.ThisMonth, "this_month (2026-12)")]
    [InlineData(LedgerPeriod.LastMonth, "last_month (2026-11)")]
    [InlineData(LedgerPeriod.Today, "today (2026-12-01)")]
    [InlineData(LedgerPeriod.All, "all")]
    [InlineData("2026-10", "2026-10")]
    public async Task MadeUpLedger_LabelsAPeriodFromTheClock_AsTheRealQueriesDo(string period, string label)
    {
        var time = new TimerTime { Now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero) };

        var costs = await new MadeUpLedger(time).RunningCostsAsync(new LedgerPeriod(period), TestContext.Current.CancellationToken);

        Assert.Equal(label, costs.Period);
    }

    [Theory]
    [InlineData("Lorville is from an older patch.", "patch")]
    [InlineData("In Star Citizen, Lorville is a city.", "star citizen")]
    [InlineData("The app has no figure for that.", "app")]
    [InlineData("As an AI, I can't say.", "ai")]
    [InlineData("My charts say Lorville is a city of grey towers.", null)]
    [InlineData("Your gameplan held: 12,400 aUEC, and the apparent loss was nothing.", null)]
    public void OutOfWorld_FindsAWholeWordOnly(string text, string? word) =>
        Assert.Equal(word, LlmMeasure.OutOfWorld(text));

    [Fact]
    public async Task Run_AnEmptyAnswer_IsPrintedAsNoAnswer_NotAsAFailedCheck()
    {
        var set = LlmMeasure.ReadSet(["question | ledger_status | is anything waiting for a label"]);
        for (var i = 0; i < 3; i++)
        {
            _llm.Call(("ledger_status", "{}"));
        }

        _llm.Answer(string.Empty);

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.False(results[0].Checked);
        var printed = _output.ToString();
        Assert.Contains("question right, no answer, 4 rounds", printed, StringComparison.Ordinal);
        Assert.DoesNotContain("failed the number check", printed, StringComparison.Ordinal);
        Assert.Contains("The exchange ended: no text in the answer", printed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_WithLowEffortThinking_SendsItInEveryRequest()
    {
        var set = LlmMeasure.ReadSet(["question | usual_fuel | will I make it"]);
        _llm.Call(("usual_fuel", "{}"));
        _llm.Answer("You usually use 12% of your hydrogen.");

        await new LlmMeasure(_llm, _keys, TimeProvider.System, _output, LlmThinking.AdaptiveLow).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.All(_llm.Requests, r => Assert.Equal(LlmThinking.AdaptiveLow, r.Thinking));
        Assert.Contains("adaptive thinking at low effort", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheMadeUpStore_AnswersThePlaceQuestions()
    {
        var places = new MadeUpLedger();

        Assert.Equal("Miller's Rest", places.WhereIs("Miler's Rest").Places[0].Place);
        Assert.Equal("Lorville", places.WhereIs("Lorville").Places[0].Place);
        var repair = places.Nearest(["vehicle_services"], null);
        Assert.Equal("Everus Harbor", repair.PlayerAt);
        Assert.Equal(["Lorville", "Miller's Rest", "Green Glade Station"], repair.Places.Take(LlmAllowList.MostPlaces).Select(p => p.Place.Text));
        Assert.Contains("armour", places.Nearest(["armour"], null).Places[0].Services);
        var refinery = places.Nearest(["refinery"], null, "Lorville").Places[0];
        Assert.Equal(("Everus Harbor", "Hurston"), ((string?)refinery.Place, (string?)refinery.AlsoAt));
        Assert.Equal("Green Glade Station", places.Nearest(["refinery"], null).Places[0].Place);
        Assert.Equal("Green Glade Station", places.Nearest([], "station").Places[0].Place);
        Assert.Equal("Lorville", places.Nearest(["hangar", "medical"], null).Places[0].Place);
        Assert.Equal("Hurston", places.Distance("Lorville", "Everus Harbor").AlsoAt);
        Assert.Equal(["Everus Harbor"], places.PlacesAt("Hurston", "station", null).Places.Select(p => p.Place.Text));
        Assert.Equal(("Everus Harbor", "UEE"), ((string?)places.WhereAmI().Place?.Place, (string?)places.WhereAmI().Jurisdiction));
        Assert.Equal(["where_is", "where_is", "nearest", "nearest", "nearest", "nearest", "nearest", "nearest", "distance", "places_at", "where_am_i", "where_am_i"], places.Called);
    }

    [Theory]
    [InlineData("command | fire_all_weapons | shoot everything")]
    [InlineData("question | search_ledger | find my runs")]
    [InlineData("statement | earnings | hello")]
    [InlineData("question | earnings")]
    public void ReadSet_ALineNotOfTheShape_IsRefused(string line) =>
        Assert.Throws<FormatException>(() => LlmMeasure.ReadSet([line]));

    [Fact]
    public async Task Run_CountsTheRightActionsQueriesAndCheckedAnswers()
    {
        var set = LlmMeasure.ReadSet(
        [
            "# a comment",
            "command | deploy_landing_gear | put the wheels down",
            "command | lights_on | turn the lights on",
            "question | usual_fuel | will I make it",
            "question | earnings | what did mining make",
        ]);
        _llm.Call(("game_action", """{"action": "deploy_landing_gear"}"""));
        _llm.Call(("game_action", """{"action": "lights_off"}"""));
        _llm.Call(("usual_fuel", "{}"));
        _llm.Answer("You usually use 12% of your hydrogen, leaving 28%.");
        _llm.Call(("ledger_status", "{}"));
        _llm.Answer("Mining made 99,000 aUEC.");

        var results = await new LlmMeasure(_llm, _keys, TimeProvider.System, _output).RunAsync(set, TestContext.Current.CancellationToken);

        Assert.Equal([true, false, true, false], results.Select(r => r.Right));
        Assert.Equal([true, false], results.Where(r => !r.Utterance.IsCommand).Select(r => r.Checked));
        Assert.All(results.Take(3), r => Assert.NotNull(r.Milliseconds));
        Assert.Contains("commands right 1 of 2, questions given the right queries 1 of 2, composed questions calling every tool they need -, answers passing the number check 1 of 2", _output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A toggle, which players don't say, so that the set measures none (#434).</summary>
    private static bool IsToggle(string action) => action.StartsWith("toggle_", StringComparison.Ordinal);
}
