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
        var result = new WhereIsResult(GameName.Of("Everus Harbor"), [Place("Lorville", "A city.")], null);

        Assert.Equal(JsonSerializer.Serialize(result, LlmJson.Default.WhereIsResult), LlmAllowList.Bounded(result));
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
        Assert.True(fields.Count > 50, $"{fields.Count} fields");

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

    private static PlaceResult Place(string name, string description) =>
        new(GameName.Of(name), "city", GameName.Of("Hurston"), GameName.Of("Stanton"), [], "1,000 km", null, description);
}
