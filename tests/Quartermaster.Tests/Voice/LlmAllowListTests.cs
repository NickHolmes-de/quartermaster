using System.Text;
using System.Text.Json;
using Quartermaster.Text;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.Voice;

public sealed class LlmAllowListTests
{
    [Fact]
    public void Bounded_AResultThatFits_IsWrittenWhole()
    {
        var result = new RecentRunsResult([Run(0)], null, "1");

        Assert.Equal(JsonSerializer.Serialize(result, LlmJson.Default.RecentRunsResult), LlmAllowList.Bounded(result));
    }

    [Fact]
    public void Bounded_MoreRowsThanTheCap_SendsTwenty_AndCountsTheRest()
    {
        var groups = Enumerable.Range(0, 25).Select(i => new EarningsGroup("contract", null, null, "1", "1", "1.0", "1", null, null)).ToList();
        var result = new EarningsResult("this_month", "activity", groups, null, "25", "25", "25.0", "1", null, "25");

        var bounded = JsonSerializer.Deserialize(LlmAllowList.Bounded(result), LlmJson.Default.EarningsResult)!;

        Assert.Equal(LlmAllowList.MostRows, bounded.Groups.Count);
        Assert.Equal(25 - LlmAllowList.MostRows, bounded.MoreGroups);
        Assert.Equal("25", bounded.Count);
    }

    [Fact]
    public void GameName_IsMadeOnlyThroughTheCleaning_AndIsCleanedAndCut()
    {
        Assert.Empty(typeof(GameName).GetConstructors());
        var name = GameName.Of("‮Marker\u001B" + new string('x', 100));

        Assert.Equal("Marker" + new string('x', GameText.LongestName - "Marker".Length), name.Text);
        Assert.Equal("Cutlass Black", GameName.OfShip("DRAK_Cutlass_Black").Text);
        Assert.Null(GameName.Of(null));
    }

    [Fact]
    public void GameName_ReadBackFromJson_IsCleanedAndCutAgain()
    {
        var json = "{\"player_at\":\"\\u202Ex" + new string('y', 100) + "\",\"places\":[]}";

        var read = JsonSerializer.Deserialize(json, LlmJson.Default.WhereIsResult)!;

        Assert.Equal(GameName.Of("x" + new string('y', 100)), read.PlayerAt);
        Assert.Equal(GameText.LongestName, read.PlayerAt!.Text.Length);
    }

    /// <summary>
    /// The text fields of the allow-list's records that hold no name from the game: each is a figure, a date, a key from
    /// the code's enums or a note from a fixed set. A string field added under any other name fails
    /// <see cref="EveryNameField_IsAGameName_AndEveryOtherTextFieldIsKnown"/> until it is a <see cref="GameName"/> or
    /// is added here.
    /// </summary>
    private static readonly string[] TextNotNames =
    [
        "activity", "age_days", "against_runs", "amount", "band", "by", "costs_so_far", "count", "date", "days_ago",
        "description", "distance", "error", "figure", "hours", "hours_flown", "hydrogen", "in_tank", "income_apart", "kind", "last", "level", "light",
        "lasts", "left_after_median", "left_after_most", "legs", "lower_quartile", "median", "middle_half", "more", "most", "note",
        "notes", "of", "open_runs", "open_runs_count", "outside_runs", "payments", "per_hour_flown", "period", "profit",
        "profit_after_running_costs", "rate", "reason", "run_rates", "running_costs", "running_costs_outside_runs",
        "runs", "runs_closed", "service", "services", "spending_apart", "spoiled", "total", "total_hours", "total_paid",
        "total_payments", "total_profit", "total_rate", "total_runs", "unknown_payments", "upper_quartile", "used",
        "versions", "visits", "waiting_for_label", "median_rate",
    ];

    /// <summary>
    /// A text field whose name is a name field's but which holds no name: a run's place among the last ten in its
    /// debrief, an ordinal (<c>3rd</c>).
    /// </summary>
    private static readonly string[] NotNamesThoughNamedSo = ["RunDebriefFigures.place"];

    [Fact]
    public void EveryNameField_IsAGameName_AndEveryOtherTextFieldIsKnown()
    {
        var fields = AllowListRecords()
            .SelectMany(type => type.GetProperties().Select(p => (Record: type.Name, Field: JsonNamingPolicy.SnakeCaseLower.ConvertName(p.Name), p.PropertyType)))
            .ToList();
        Assert.True(fields.Count > 100);

        foreach (var (record, field, type) in fields)
        {
            if (type == typeof(GameName))
            {
                Assert.True(NumberCheck.NameFields.Contains(field), $"{record}.{field} is a name the number check doesn't take out");
            }
            else if (type == typeof(string) || type == typeof(IReadOnlyList<string>))
            {
                if (NumberCheck.NameFields.Contains(field))
                {
                    Assert.True(NotNamesThoughNamedSo.Contains($"{record}.{field}"), $"{record}.{field} is a name field typed as text");
                }
                else
                {
                    Assert.True(TextNotNames.Contains(field), $"{record}.{field} is text that is neither a GameName nor known to hold no name");
                }
            }
        }
    }

    /// <summary>Every record the allow-list's JSON context writes, and every record they hold, at any depth.</summary>
    private static HashSet<Type> AllowListRecords()
    {
        var found = new HashSet<Type>();
        var waiting = new Queue<Type>(typeof(LlmJson).GetCustomAttributesData()
            .Where(a => a.AttributeType == typeof(System.Text.Json.Serialization.JsonSerializableAttribute))
            .Select(a => (Type)a.ConstructorArguments[0].Value!));
        while (waiting.TryDequeue(out var type))
        {
            if (type.Namespace != typeof(LlmJson).Namespace || type == typeof(GameName) || !found.Add(type))
            {
                continue;
            }

            foreach (var property in type.GetProperties())
            {
                var held = property.PropertyType.IsGenericType ? property.PropertyType.GetGenericArguments()[0] : property.PropertyType;
                waiting.Enqueue(held);
            }
        }

        return found;
    }

    [Fact]
    public void Bounded_AResultTooLarge_IsCutFromTheEnd_EachRowCounted()
    {
        var groups = Enumerable.Range(0, 200).Select(i => new EarningsGroup($"activity {i:D3}", null, null, "1", "1,000", "1.0", "1,000", null, ["1,000"])).ToList();
        var result = new EarningsResult("this_month", "activity", groups, 3, "200", "200,000", "200.0", "1,000", null, "203");

        var json = LlmAllowList.Bounded(result);

        Assert.True(Encoding.UTF8.GetByteCount(json) <= LlmAllowList.LargestResult);
        var bounded = JsonSerializer.Deserialize(json, LlmJson.Default.EarningsResult)!;
        Assert.Equal(groups.Take(bounded.Groups.Count).Select(g => g.Activity), bounded.Groups.Select(g => g.Activity));
        Assert.Equal(3 + 200 - bounded.Groups.Count, bounded.MoreGroups);
        Assert.True(bounded.Groups.Count > 0);
    }

    [Fact]
    public void Bounded_APlaceTool_GivesAtMostThreePlaces_WithinTheSmallerBound()
    {
        var places = Enumerable.Range(0, 5).Select(i => Place($"Place {i}", new string('x', 290))).ToList();

        var json = LlmAllowList.Bounded(new WhereIsResult(GameName.Of("Lorville"), places, null));

        Assert.True(Encoding.UTF8.GetByteCount(json) <= LlmAllowList.LargestPlaceResult);
        var bounded = JsonSerializer.Deserialize(json, LlmJson.Default.WhereIsResult)!;
        Assert.InRange(bounded.Places.Count, 1, LlmAllowList.MostPlaces);
        Assert.Equal("Place 0", bounded.Places[0].Place);
    }

    [Fact]
    public void Bounded_PlacesAt_CapsAtTenAndCountsTheRest()
    {
        var places = Enumerable.Range(0, 15).Select(i => new PlaceUnderResult(GameName.Of($"Outpost {i}"), "outpost", null)).ToList();

        var bounded = JsonSerializer.Deserialize(LlmAllowList.Bounded(new PlacesAtResult(null, null, null, places, null, null, "15")), LlmJson.Default.PlacesAtResult)!;

        Assert.Equal(LlmAllowList.MostPlacesAt, bounded.Places.Count);
        Assert.Equal(5, bounded.More);
    }

    [Fact]
    public void Bounded_AResultWithNothingToCut_IsWrittenWholeEvenPastItsBound()
    {
        var result = new DistanceResult(Place("A", new string('x', 1_500)), Place("B", new string('y', 1_500)), "1,000 km", null, null);

        var json = LlmAllowList.Bounded(result);

        Assert.True(Encoding.UTF8.GetByteCount(json) > LlmAllowList.LargestPlaceResult);
        Assert.Equal(JsonSerializer.Serialize(result, LlmJson.Default.DistanceResult), json);
    }

    private static RunResult Run(int i) => new("contract", GameName.Of("Cutlass Black"), null, "2026-11-28", "12,400", "0.6", "20,700", i.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static PlaceResult Place(string name, string description) =>
        new(GameName.Of(name), "city", GameName.Of("Hurston"), GameName.Of("Stanton"), [], "1,000 km", null, description);
}
