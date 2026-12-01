using System.Text;
using System.Text.Json;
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

        var json = LlmAllowList.Bounded(new WhereIsResult("Lorville", places, null));

        Assert.True(Encoding.UTF8.GetByteCount(json) <= LlmAllowList.LargestPlaceResult);
        var bounded = JsonSerializer.Deserialize(json, LlmJson.Default.WhereIsResult)!;
        Assert.InRange(bounded.Places.Count, 1, LlmAllowList.MostPlaces);
        Assert.Equal("Place 0", bounded.Places[0].Place);
    }

    [Fact]
    public void Bounded_PlacesAt_CapsAtTenAndCountsTheRest()
    {
        var places = Enumerable.Range(0, 15).Select(i => new PlaceUnderResult($"Outpost {i}", "outpost", null)).ToList();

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

    private static RunResult Run(int i) => new("contract", "Cutlass Black", null, "2026-11-28", "12,400", "0.6", "20,700", i.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static PlaceResult Place(string name, string description) =>
        new(name, "city", "Hurston", "Stanton", [], "1,000 km", null, description);
}
