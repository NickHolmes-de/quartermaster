using Quartermaster.Text;

namespace Quartermaster.Tests.Text;

public sealed class SentenceTests
{
    [Fact]
    public void Split_AtAStopFollowedBySpace_KeepsEachStop() =>
        Assert.Equal(["One.", "Two!", "Three?", "Four"], Sentence.Split("One. Two!\nThree?  Four"));

    [Fact]
    public void Split_AStopWithNoSpaceAfter_IsNoEnd() =>
        Assert.Equal(["Pay 1.5 now.", "Done."], Sentence.Split("Pay 1.5 now. Done."));

    [Fact]
    public void Split_EmptyOrSpaces_GivesNone()
    {
        Assert.Empty(Sentence.Split(string.Empty));
        Assert.Empty(Sentence.Split("   "));
    }

    [Theory]
    [InlineData("You need Sr. Contractor standing.", new[] { "You need Sr. Contractor standing." })]
    [InlineData("Jr. Pilot, St. Mary and the Mk. II stay whole.", new[] { "Jr. Pilot, St. Mary and the Mk. II stay whole." })]
    [InlineData("Take No. 3 next. No. You lack it.", new[] { "Take No. 3 next.", "No.", "You lack it." })]
    [InlineData("It is the first. Str. Kept apart. Mk.", new[] { "It is the first.", "Str.", "Kept apart.", "Mk." })]
    public void Split_AfterAnAbbreviation_IsNoEnd(string text, string[] sentences) =>
        Assert.Equal(sentences, Sentence.Split(text));

    [Theory]
    [InlineData("a. b", 1, true)]
    [InlineData("a!\nb", 1, true)]
    [InlineData("a?\tb", 1, true)]
    [InlineData("a.x", 1, false)]
    [InlineData("a, b", 1, false)]
    [InlineData("a.", 1, false)]
    [InlineData("Sr. C", 2, false)]
    [InlineData("aSr. C", 3, true)]
    [InlineData("No. 3", 2, false)]
    [InlineData("No. ", 2, true)]
    public void EndsAt_IsAStopBeforeWhiteSpace_NotAfterAnAbbreviation(string text, int at, bool ends) =>
        Assert.Equal(ends, Sentence.EndsAt(text, at));

    [Theory]
    [InlineData("No. ", 2, true)]
    [InlineData("So No. ", 5, true)]
    [InlineData("No. 3", 2, false)]
    [InlineData("Go. ", 2, false)]
    [InlineData("No! ", 2, false)]
    public void WaitsAt_IsANoAndItsSpaceAtTheEnd(string text, int at, bool waits) =>
        Assert.Equal(waits, Sentence.WaitsAt(text, at));

    [Theory]
    [InlineData("mining", "Mining")]
    [InlineData("", "")]
    public void Capital_UpperCasesTheFirstLetter(string word, string capital) =>
        Assert.Equal(capital, Sentence.Capital(word));
}
