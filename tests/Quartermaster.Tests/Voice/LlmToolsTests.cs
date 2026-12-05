using System.Text;
using System.Text.Json;
using Quartermaster.Voice.Llm;
using Quartermaster.Voice.Phrases;

namespace Quartermaster.Tests.Voice;

public sealed class LlmToolsTests
{
    /// <summary>The case <see cref="LlmTools.Parse"/> gives, unwrapped from the unions: a query's own call, the action, or the refusal.</summary>
    internal static object Parse(string id, string name, JsonElement input)
    {
        var call = LlmTools.Parse(id, name, input);
        return (call.Value is QueryCall query ? query.Value : call.Value)!;
    }

    [Theory]
    [InlineData("earnings", """{"period": "this_month", "by": "activity"}""", "EarningsCall")]
    [InlineData("earnings", """{"period": "2026-03", "by": "faction"}""", "EarningsCall")]
    [InlineData("recent_runs", """{"count": 3, "activity": "any"}""", "RecentRunsCall")]
    [InlineData("running_costs", """{"period": "all"}""", "RunningCostsCall")]
    [InlineData("ledger_status", "{}", "LedgerStatusCall")]
    [InlineData("fuel_routes", """{"ship": "current"}""", "FuelRoutesCall")]
    [InlineData("fuel_routes", """{"ship": "all"}""", "FuelRoutesCall")]
    [InlineData("fuel_routes", """{"ship": "all", "from": "Everus Harbor", "to": "Lorville"}""", "FuelRoutesCall")]
    [InlineData("fuel_routes", """{"ship": "current", "to": "Lorville"}""", "FuelRoutesCall")]
    [InlineData("costs_by_stop", """{"period": "all", "kind": "fuel", "place": "Lorville"}""", "CostsByStopCall")]
    [InlineData("earnings_by_place", """{"period": "all", "by": "body", "place": "Hurston"}""", "EarningsByPlaceCall")]
    [InlineData("usual_fuel", "{}", "UsualFuelCall")]
    [InlineData("where_is", """{"place": "Shepherd's Rest"}""", "WhereIsCall")]
    [InlineData("nearest", """{"services": ["vehicle_services"]}""", "NearestCall")]
    [InlineData("nearest", """{"services": ["hangar", "medical"]}""", "NearestCall")]
    [InlineData("nearest", """{"kind": "station"}""", "NearestCall")]
    [InlineData("nearest", """{"services": [], "kind": "jump_point"}""", "NearestCall")]
    [InlineData("nearest", """{"services": ["refinery"], "kind": "station", "near": "Port Tressler"}""", "NearestCall")]
    [InlineData("distance", """{"from": "Orbituary", "to": "Shepherd's Rest"}""", "DistanceCall")]
    [InlineData("distance", """{"to": "Shepherd's Rest"}""", "DistanceCall")]
    [InlineData("last_visit", """{"place": "Lorville"}""", "LastVisitCall")]
    [InlineData("places_at", """{"body": "Hurston"}""", "PlacesAtCall")]
    [InlineData("where_am_i", "{}", "WhereAmICall")]
    [InlineData("costs_by_stop", """{"period": "this_month", "kind": "repair"}""", "CostsByStopCall")]
    [InlineData("costs_by_stop", """{"period": "all", "kind": "any"}""", "CostsByStopCall")]
    [InlineData("earnings_by_place", """{"period": "this_month", "by": "stop"}""", "EarningsByPlaceCall")]
    [InlineData("earnings_by_place", """{"period": "2026-10", "by": "body"}""", "EarningsByPlaceCall")]
    [InlineData("day_route", """{"period": "today"}""", "DayRouteCall")]
    [InlineData("day_route", """{"period": "yesterday"}""", "DayRouteCall")]
    [InlineData("earnings", """{"period": "today", "by": "activity"}""", "EarningsCall")]
    [InlineData("earnings", """{"period": "yesterday", "by": "ship"}""", "EarningsCall")]
    [InlineData("running_costs", """{"period": "today"}""", "RunningCostsCall")]
    [InlineData("running_costs", """{"period": "yesterday"}""", "RunningCostsCall")]
    [InlineData("costs_by_stop", """{"period": "today", "kind": "fuel"}""", "CostsByStopCall")]
    [InlineData("costs_by_stop", """{"period": "yesterday", "kind": "any"}""", "CostsByStopCall")]
    [InlineData("earnings_by_place", """{"period": "today", "by": "stop"}""", "EarningsByPlaceCall")]
    [InlineData("earnings_by_place", """{"period": "yesterday", "by": "body"}""", "EarningsByPlaceCall")]
    [InlineData("places_at", """{"body": "Daymar", "kind": "outpost", "service": "cargo"}""", "PlacesAtCall")]
    public void Parse_AnInputTheSchemaAllows_IsItsCall(string name, string input, string call) =>
        Assert.Equal(call, Parse("toolu_1", name, Json(input)).GetType().Name);

    [Theory]
    [InlineData("earnings", """{"period": "Lorville", "by": "activity"}""")]
    [InlineData("earnings", """{"period": "2026-13", "by": "activity"}""")]
    [InlineData("earnings", """{"period": "all", "by": "stop"}""")]
    [InlineData("earnings", """{"period": "all"}""")]
    [InlineData("earnings", """{"period": "all", "by": "ship", "name": "MARKER"}""")]
    [InlineData("recent_runs", """{"count": 6, "activity": "any"}""")]
    [InlineData("recent_runs", """{"count": "two", "activity": "any"}""")]
    [InlineData("recent_runs", """{"count": 2, "activity": "piracy"}""")]
    [InlineData("ledger_status", """{"search": "anything"}""")]
    [InlineData("delete_ledger", "{}")]
    [InlineData("running_costs", "[]")]
    [InlineData("fuel_routes", """{"ship": "Cutlass Black"}""")]
    [InlineData("fuel_routes", "{}")]
    [InlineData("usual_fuel", """{"from": "Everus Harbor", "to": "Lorville"}""")]
    [InlineData("where_is", "{}")]
    [InlineData("where_is", """{"place": ""}""")]
    [InlineData("where_is", """{"place": "   "}""")]
    [InlineData("where_is", """{"place": 4}""")]
    [InlineData("where_is", """{"place": "Lorville", "from": "Area18"}""")]
    [InlineData("nearest", """{"services": ["repair"]}""")]
    [InlineData("nearest", """{"services": ["Buy Hats"]}""")]
    [InlineData("nearest", """{"services": "refinery"}""")]
    [InlineData("nearest", """{"services": ["refinery", 3]}""")]
    [InlineData("nearest", """{"services": ["refinery", "refinery"]}""")]
    [InlineData("nearest", """{"services": ["refinery", "medical", "hangar", "food"]}""")]
    [InlineData("nearest", """{"services": []}""")]
    [InlineData("nearest", "{}")]
    [InlineData("nearest", """{"kind": "star"}""")]
    [InlineData("nearest", """{"kind": "Station"}""")]
    [InlineData("nearest", """{"kind": null, "services": ["medical"]}""")]
    [InlineData("nearest", """{"service": "refinery"}""")]
    [InlineData("nearest", """{"services": ["refinery"], "near": ""}""")]
    [InlineData("nearest", """{"services": ["refinery"], "near": 3}""")]
    [InlineData("distance", """{"from": "Orbituary"}""")]
    [InlineData("last_visit", "{}")]
    [InlineData("last_visit", """{"place": "Lorville", "period": "all"}""")]
    [InlineData("distance", """{"from": "Orbituary", "to": " "}""")]
    [InlineData("distance", """{"from": "", "to": "Lorville"}""")]
    [InlineData("distance", """{"from": null, "to": "Lorville"}""")]
    [InlineData("distance", """{"from": "Orbituary", "to": "Lorville", "via": "Area18"}""")]
    [InlineData("places_at", "{}")]
    [InlineData("where_am_i", """{"stop": "OOC_Stanton_1b"}""")]
    [InlineData("costs_by_stop", """{"period": "all"}""")]
    [InlineData("earnings_by_place", """{"period": "all", "by": "system"}""")]
    [InlineData("earnings_by_place", """{"by": "stop"}""")]
    [InlineData("day_route", """{"period": "2026-11"}""")]
    [InlineData("day_route", """{"period": "this_month"}""")]
    [InlineData("day_route", """{"period": "all"}""")]
    [InlineData("day_route", """{"period": "2026-11-29"}""")]
    [InlineData("day_route", """{"day": "today"}""")]
    [InlineData("day_route", "{}")]
    [InlineData("earnings", """{"period": "2026-11-29", "by": "activity"}""")]
    [InlineData("earnings", """{"period": "tomorrow", "by": "activity"}""")]
    [InlineData("costs_by_stop", """{"period": "all", "kind": "unknown"}""")]
    [InlineData("costs_by_stop", """{"period": "all", "kind": "any", "place": ""}""")]
    [InlineData("earnings_by_place", """{"period": "all", "by": "stop", "place": 3}""")]
    [InlineData("fuel_routes", """{"ship": "all", "from": " "}""")]
    [InlineData("fuel_routes", """{"ship": "all", "to": "a name far longer than the sixty four characters any place name may have"}""")]
    [InlineData("costs_by_stop", """{"period": "all", "kind": "repair", "stop": "Lorville"}""")]
    [InlineData("places_at", """{"body": ""}""")]
    [InlineData("places_at", """{"body": "Hurston", "kind": "star"}""")]
    [InlineData("places_at", """{"body": "Hurston", "kind": null}""")]
    [InlineData("places_at", """{"body": "Hurston", "service": "repair"}""")]
    [InlineData("places_at", """{"body": "Hurston", "services": ["cargo"]}""")]
    public void Parse_AnInputTheSchemaRefuses_RunsNoQuery(string name, string input) =>
        Assert.IsType<RefusedCall>(Parse("toolu_1", name, Json(input)));

    [Fact]
    public void Parse_WhereIs_TakesTheNameUpToSixtyFourCharacters()
    {
        var call = Assert.IsType<WhereIsCall>(Parse("toolu_1", "where_is", Json($$"""{"place": "{{new string('x', 64)}}"}""")));

        Assert.Equal(64, call.Place.Length);
        Assert.IsType<RefusedCall>(Parse("toolu_1", "where_is", Json($$"""{"place": "{{new string('x', 65)}}"}""")));
        Assert.IsType<RefusedCall>(Parse("toolu_1", "distance", Json($$"""{"from": "Lorville", "to": "{{new string('x', 65)}}"}""")));
        Assert.IsType<RefusedCall>(Parse("toolu_1", "nearest", Json($$"""{"services": ["medical"], "near": "{{new string('x', 65)}}"}""")));
    }

    [Fact]
    public void Parse_NearestAndDistance_TakeTheNamesGiven()
    {
        var nearest = Assert.IsType<NearestCall>(Parse("toolu_1", "nearest", Json("""{"services": ["refinery", "food"], "kind": "station", "near": "Port Tressler"}""")));
        var alone = Assert.IsType<NearestCall>(Parse("toolu_1", "nearest", Json("""{"kind": "outpost"}""")));
        var distance = Assert.IsType<DistanceCall>(Parse("toolu_1", "distance", Json("""{"from": "Orbituary", "to": "Shepherd's Rest"}""")));

        Assert.Equal(["refinery", "food"], nearest.Services);
        Assert.Equal(("station", "Port Tressler"), (nearest.Kind, nearest.Near));
        Assert.Equal(("outpost", (string?)null), (alone.Kind, alone.Near));
        Assert.Empty(alone.Services);
        Assert.Equal(("Orbituary", "Shepherd's Rest"), (distance.From, distance.To));
        var fromHere = Assert.IsType<DistanceCall>(Parse("toolu_1", "distance", Json("""{"to": "Shepherd's Rest"}""")));
        Assert.Equal(((string?)null, "Shepherd's Rest"), (fromHere.From, fromHere.To));
        var at = Assert.IsType<PlacesAtCall>(Parse("toolu_1", "places_at", Json("""{"body": "Daymar", "service": "cargo"}""")));
        Assert.Equal(("Daymar", (string?)null, "cargo"), (at.Body, at.Kind, at.Service));
    }

    /// <summary>
    /// Each tool the request lists parses to a case of its own, never another tool's query nor a refusal, so that a
    /// tool added to <see cref="LlmTools.All"/> without its case is caught (#246).
    /// </summary>
    [Fact]
    public void Parse_EachToolOfAll_GivesItsOwnCase()
    {
        var inputs = new Dictionary<string, (string Input, Type Case)>
        {
            [LlmTools.Earnings] = ("""{"period": "all", "by": "ship"}""", typeof(EarningsCall)),
            [LlmTools.RecentRuns] = ("""{"count": 1, "activity": "any"}""", typeof(RecentRunsCall)),
            [LlmTools.RunningCosts] = ("""{"period": "all"}""", typeof(RunningCostsCall)),
            [LlmTools.LedgerStatus] = ("{}", typeof(LedgerStatusCall)),
            [LlmTools.FuelRoutes] = ("""{"ship": "all"}""", typeof(FuelRoutesCall)),
            [LlmTools.UsualFuel] = ("{}", typeof(UsualFuelCall)),
            [LlmTools.LastVisit] = ("""{"place": "Lorville"}""", typeof(LastVisitCall)),
            [LlmTools.CostsByStop] = ("""{"period": "all", "kind": "any"}""", typeof(CostsByStopCall)),
            [LlmTools.EarningsByPlace] = ("""{"period": "all", "by": "stop"}""", typeof(EarningsByPlaceCall)),
            [LlmTools.DayRoute] = ("""{"period": "today"}""", typeof(DayRouteCall)),
            [LlmTools.GameAction] = ($$"""{"action": "{{Quartermaster.Voice.Phrases.PhraseTable.Commands[0].Name}}"}""", typeof(GameActionCall)),
            [LlmTools.WhereIs] = ("""{"place": "Lorville"}""", typeof(WhereIsCall)),
            [LlmTools.Nearest] = ("""{"kind": "station"}""", typeof(NearestCall)),
            [LlmTools.Distance] = ("""{"from": "Lorville", "to": "Area18"}""", typeof(DistanceCall)),
            [LlmTools.PlacesAt] = ("""{"body": "Daymar"}""", typeof(PlacesAtCall)),
            [LlmTools.WhereAmI] = ("{}", typeof(WhereAmICall)),
            [LlmTools.HydrogenAtThisBurn] = ("{}", typeof(HydrogenCall)),
            [LlmTools.PlayerStatus] = ("{}", typeof(PlayerStatusCall)),
            [LlmTools.ShipStatus] = ("{}", typeof(ShipStatusCall)),
            [LlmTools.Query] = ("""{"sql": "SELECT ship FROM runs"}""", typeof(SqlQueryCall)),
        };

        Assert.Equal(LlmTools.All.Select(t => t.Name).Order(StringComparer.Ordinal), inputs.Keys.Order(StringComparer.Ordinal));
        Assert.All(LlmTools.All, tool =>
        {
            var call = LlmTools.Parse("toolu_1", tool.Name, Json(inputs[tool.Name].Input));
            Assert.IsType(inputs[tool.Name].Case, call.Value is QueryCall query ? query.Value : call.Value);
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
    public void CostKinds_AreTheLedgersRunningCostsAndAny() =>
        Assert.Equal(
            [Quartermaster.Ledger.RunningCosts.Fuel, Quartermaster.Ledger.RunningCosts.Repair, Quartermaster.Ledger.RunningCosts.Ammunition, "any"],
            LlmTools.CostKinds);

    [Fact]
    public void RecentRuns_SchemaListsTheActivitiesAndAny()
    {
        var schema = LlmTools.Ledger.Single(tool => tool.Name == LlmTools.RecentRuns).InputSchema;
        using var document = JsonDocument.Parse(schema);
        var activities = document.RootElement.GetProperty("properties").GetProperty("activity").GetProperty("enum").EnumerateArray().Select(e => e.GetString());

        Assert.Equal([.. Quartermaster.Ledger.Activities.All, "any"], activities);
    }

    [Fact]
    public void Parse_RecentRuns_TakesTheActivity()
    {
        var call = Assert.IsType<RecentRunsCall>(Parse("toolu_1", "recent_runs", Json("""{"count": 2, "activity": "mining"}""")));

        Assert.Equal((2, "mining"), (call.Count, call.Activity));
    }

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
    public void UsualFuel_PointsToNearestWithVehicleServices()
    {
        var description = LlmTools.All.Single(t => t.Name == LlmTools.UsualFuel).Description;

        Assert.Contains("call nearest with the vehicle_services service in the same response", description, StringComparison.Ordinal);
    }

    [Fact]
    public void EarningsByPlace_PointsToDistanceFromThePlayerForHowFar()
    {
        var description = LlmTools.All.Single(t => t.Name == LlmTools.EarningsByPlace).Description;
        var distance = LlmTools.All.Single(t => t.Name == LlmTools.Distance);

        Assert.Contains("For how far such a place is from the player, pass its name to distance as to, with no from.", description, StringComparison.Ordinal);
        Assert.Contains("leave from out for where the player is", distance.Description, StringComparison.Ordinal);
        Assert.Equal("""["to"]""", Json(distance.InputSchema).GetProperty("required").GetRawText());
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
    public void FuelRoutes_SaysASpreadAsItsWordsGiveIt()
    {
        var description = LlmTools.All.Single(t => t.Name == LlmTools.FuelRoutes).Description;

        Assert.Contains("the spread in words (middle_half)", description, StringComparison.Ordinal);
        Assert.EndsWith("Say a spread as middle_half words it.", description, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryPlaceParameter_NamesTheToolsWhoseNamesFeedIt()
    {
        string[] places = ["place", "near", "from", "to", "body"];
        foreach (var tool in LlmTools.All)
        {
            foreach (var parameter in Json(tool.InputSchema).GetProperty("properties").EnumerateObject().Where(p => places.Contains(p.Name)))
            {
                Assert.Contains("fuel_routes, earnings_by_place, costs_by_stop or day_route returned", parameter.Value.GetProperty("description").GetString(), StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void TheSystemPrompt_HoldsNoRoutingOfAQuery()
    {
        foreach (var tool in LlmTools.Queries)
        {
            Assert.DoesNotContain("call " + tool.Name, Answers.SystemPrompt, StringComparison.Ordinal);
            if (tool.Name.Contains('_', StringComparison.Ordinal))
            {
                Assert.DoesNotContain(tool.Name, Answers.SystemPrompt, StringComparison.Ordinal);
            }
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
    public void Passes_NoFigureFromAPlacesDescription_ThoughItsWordsAreFine()
    {
        var check = new NumberCheck();
        check.AllowResult("""{"places": [{"place": "Pyro IV", "kind": "planet", "distance": "1,200 km", "description": "A world mined for 300 years."}]}""");

        Assert.True(check.Passes("Pyro IV is a planet about 1,200 km away, a world long mined."));
        Assert.False(check.Passes("It has been mined for 300 years."));
    }

    [Fact]
    public void Numbers_ReadsWordsAndDigits()
    {
        Assert.Equal([12_400m, 0.6m], NumberCheck.Numbers("twelve thousand four hundred, then zero point six"));
        Assert.Equal([1_005m], NumberCheck.Numbers("1,005"));
        Assert.Empty(NumberCheck.Numbers("the best one"));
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
        RouteKindResult[] kinds = [new("hydrogen", "5", new SpreadResult("12%", "10%", "14%"), null), new("quantum", "3", null, ["9%", "11%", "13%"])];
        var result = new FuelRoutesResult(null, [new(GameName.Of("Cutlass Black"), GameName.Of("Everus Harbor"), GameName.Of("Lorville"), "5", kinds, null)], null, [], null, "1");

        var json = JsonSerializer.Serialize(result, LlmJson.Default.FuelRoutesResult);
        Assert.Contains("\"middle_half\":\"half of the legs used 10% to 14%\"", json, StringComparison.Ordinal);
        Assert.Single(json.Split("middle_half").Skip(1));
        var check = new NumberCheck();
        check.AllowResult(json);
        Assert.True(check.Passes(Sentence));

        var unworded = new NumberCheck();
        unworded.AllowResult("""{"routes": [{"kinds": [{"kind": "hydrogen", "legs": "5", "spread": {"median": "12%", "lower_quartile": "10%", "upper_quartile": "14%"}}]}]}""");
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
    public void Passes_ADigitInABodyOrAJurisdiction_AsAName()
    {
        var check = new NumberCheck();
        check.AllowResult("""{"places": [{"body": "Moon 42", "runs": "2"}], "jurisdiction": "Zone 7"}""");

        Assert.True(check.Passes("Moon 42 had 2 runs, in Zone 7."));
        Assert.False(check.Passes("It had 42 runs."));
    }

    [Fact]
    public void ReadsADateAsOneFigure_AllowedOnlyWhereTodayACallOrAResultGaveIt()
    {
        var check = new NumberCheck();
        check.AllowToday(new DateOnly(2026, 11, 30));
        check.AllowInputs(new RunningCostsCall("id", new LedgerPeriod("2026-10")));
        check.AllowInputs(new RecentRunsCall("id", 3, null));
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
            LlmTools.Ledger,
            [
                new("user", [new TextBlock("what did I make")]),
                new("assistant", [new ToolUseBlock("toolu_1", "ledger_status", JsonElement.Parse("{}"))]),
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
        Assert.Equal(LlmTools.Ledger.Count, root.GetProperty("tools").GetArrayLength());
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
            Event("""{"type":"content_block_start","index":2,"content_block":{"type":"tool_use","id":"toolu_1","name":"usual_fuel","input":{}}}"""),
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
            Event("""{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"toolu_9","name":"earnings","input":{}}}"""),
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

    private static LlmRequest Request() => new(LlmModels.Exchange, 1024, "system", LlmTools.Ledger, [new("user", [new TextBlock("hello")])], false);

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
