using Quartermaster.App;
using Quartermaster.Places;
using Quartermaster.Tests.Places;
using Quartermaster.Text;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.App;

/// <summary>What the <c>places</c> view holds of a place: its description as it is sent, and its kind's name.</summary>
public sealed class PlacesAdapterTests
{
    [Theory]
    [InlineData("A gate station. Built 40 years ago, it guards the jump. Its lights never dim.", "A gate station. Its lights never dim.")]
    [InlineData("A gate station, 40 years old.", null)]
    [InlineData("A gate station. Forty years old.", "A gate station. Forty years old.")]
    public void Description_LeavesOutEachSentenceWithADigit(string stored, string? sent) =>
        Assert.Equal(sent, PlacesAdapter.Description(TestPlaces.Store().Places[0] with { Description = stored }));

    [Fact]
    public void Description_ALongOne_IsCutAtThreeHundred() =>
        Assert.Equal(GameText.LongestDescription, PlacesAdapter.Description(TestPlaces.Store().Places[0] with { Description = new string('x', 400) })!.Length);

    [Fact]
    public void Description_IsCleanedOfGameTextsCharacters() =>
        Assert.Equal("A gate station on the edge.", PlacesAdapter.Description(TestPlaces.Store().Places[0] with { Description = "A gate‮ station on the edge." }));

    [Fact]
    public void Kinds_AreEachAPlaceKindsName()
    {
        Assert.Equal(
            LlmTools.Kinds.Order(StringComparer.Ordinal),
            Enum.GetValues<PlaceKind>().Select(k => k.ToolKind).Where(LlmTools.Kinds.Contains).Order(StringComparer.Ordinal));
        Assert.Equal("jump_point", PlaceKind.JumpPoint.ToolKind);
        Assert.Equal("point_of_interest", PlaceKind.PointOfInterest.ToolKind);
    }
}
