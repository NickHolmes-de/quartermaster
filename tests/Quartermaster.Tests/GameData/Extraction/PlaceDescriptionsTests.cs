using Quartermaster.GameData.Extraction;
using Quartermaster.Text;

namespace Quartermaster.Tests.GameData.Extraction;

/// <summary>A place's own description, against made-up texts (DEV-7).</summary>
public sealed class PlaceDescriptionsTests
{
    [Theory]
    [InlineData(@"Line one.\nLine two.", "Line one. Line two.")]
    [InlineData("A <EM4>bold</EM4> claim.", "A bold claim.")]
    [InlineData("Ask ~mission(Contractor|Name) here.", "Ask here.")]
    [InlineData("Hidden‮ text​ here.", "Hidden text here.")]
    [InlineData("  Spaced    out  ", "Spaced out")]
    public void Clean_TakesOutMarkupAndGame13sCharacters(string text, string cleaned) =>
        Assert.Equal(cleaned, PlaceDescriptions.Clean(text));

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("<EM4></EM4>")]
    public void Clean_NothingLeft_IsNull(string? text) =>
        Assert.Null(PlaceDescriptions.Clean(text));

    [Fact]
    public void Cap_ALongText_IsCutAfterTheLastSentenceWithinTheBound()
    {
        var first = new string('a', 200) + ".";
        var text = first + " " + new string('b', 150) + ". More.";

        Assert.Equal(first, PlaceDescriptions.Cap(text));
    }

    [Fact]
    public void Cap_ALongTextWithNoStop_IsCutAtTheLastSpace()
    {
        var text = string.Join(' ', Enumerable.Repeat("word", 80));

        var capped = PlaceDescriptions.Cap(text);

        Assert.True(capped.Length <= GameText.LongestDescription);
        Assert.EndsWith("word", capped, StringComparison.Ordinal);
        Assert.StartsWith(capped + " word", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Keep_ATextThreePlacesShare_IsKeptForNone_AndOneTwoShare_ForBoth()
    {
        var kept = PlaceDescriptions.Keep(["Template.", "Own.", "Template.", "Pair.", "Template", "Pair.", null, "Template."]);

        Assert.Equal([null, "Own.", null, "Pair.", "Template", "Pair.", null, null], kept);
    }
}
