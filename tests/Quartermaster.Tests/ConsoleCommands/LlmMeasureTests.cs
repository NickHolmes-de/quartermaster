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

        Assert.Equal(24, set.Count(u => u.IsCommand));
        Assert.Equal(36, set.Count(u => !u.IsCommand));
        Assert.True(set.Count <= ExchangeBudget.Most);
        Assert.All(set.Where(u => u.IsCommand), u => Assert.True(PhraseMatcher.Match(u.Words) is Unmatched, u.Words));
        Assert.All(LlmTools.Queries, tool => Assert.Contains(set, u => u.Expected.Contains(tool.Name)));
    }

    [Fact]
    public void TheMadeUpStore_AnswersThePlaceQuestions()
    {
        var places = new MadeUpLedger();

        Assert.Equal("Miller's Rest", places.WhereIs("Miler's Rest").Places[0].Place);
        Assert.Equal("Lorville", places.WhereIs("Lorville").Places[0].Place);
        var repair = places.Nearest(["vehicle_services"], null);
        Assert.Equal("Everus Harbor", repair.PlayerAt);
        Assert.Equal(["Lorville", "Miller's Rest", "Green Glade Station"], repair.Places.Select(p => p.Place));
        Assert.Contains("armour", places.Nearest(["armour"], null).Places[0].Services);
        var refinery = places.Nearest(["refinery"], null, "Lorville").Places[0];
        Assert.Equal(("Everus Harbor", "Hurston"), (refinery.Place, refinery.AlsoAt));
        Assert.Equal("Green Glade Station", places.Nearest([], "station").Places[0].Place);
        Assert.Equal("Lorville", places.Nearest(["hangar", "medical"], null).Places[0].Place);
        Assert.Equal("Hurston", places.Distance("Lorville", "Everus Harbor").AlsoAt);
        Assert.Equal(["Everus Harbor"], places.PlacesAt("Hurston", "station", null).Places.Select(p => p.Place));
        Assert.Equal(("Everus Harbor", "UEE"), (places.WhereAmI().Place?.Place, places.WhereAmI().Jurisdiction));
        Assert.Equal(["where_is", "where_is", "nearest", "nearest", "nearest", "nearest", "nearest", "distance", "places_at", "where_am_i", "where_am_i"], places.Called);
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
        Assert.Contains("commands right 1 of 2, questions given the right queries 1 of 2, answers passing the number check 1 of 2", _output.ToString(), StringComparison.Ordinal);
    }
}
