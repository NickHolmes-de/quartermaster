using Mags.Voice.Llm;

namespace Mags.Tests.Voice;

public sealed class ReasoningTests
{
    [Theory]
    [InlineData("This is an opinion question, so I can answer from my own experience without querying, though I'll keep any figures out of it.")]
    [InlineData("This is a matter of opinion, so no query is needed.")]
    [InlineData("No queries needed here.")]
    [InlineData("I queried the books already.")]
    [InlineData("The player is checking the mic.")]
    [InlineData("The player's asking who I am.")]
    [InlineData("THE PLAYER wants an opinion.")]
    public void Is_ASentenceNamingAQueryOrThePlayer_IsReasoning(string sentence) =>
        Assert.True(Reasoning.Is(sentence));

    [Theory]
    [InlineData("The Cutlass, every time.")]
    [InlineData("The query found 41,000 aUEC.")]
    [InlineData("The players at Lorville pay well.")]
    [InlineData("Queryville is not on my charts.")]
    [InlineData("A player piano, now that's a thing.")]
    [InlineData("")]
    public void Is_ASentenceWithAFigureOrNoneOfTheWords_IsNotReasoning(string sentence) =>
        Assert.False(Reasoning.Is(sentence));

    [Fact]
    public void At_GivesEachSentenceOfReasoningTheTextOpensWith_AndTheFirstLabel()
    {
        var opening = Reasoning.At("Mags here. The player wants an opinion. No query is needed. Mags: The Cutlass, every time. No query for that.");

        Assert.Equal("Mags here.", opening.Label);
        Assert.Equal(["The player wants an opinion.", "No query is needed."], opening.Held);
    }

    [Fact]
    public void At_ALabelAfterTheReasoning_IsFound()
    {
        var opening = Reasoning.At("This is opinion, so no query is needed. **Mags:** The Cutlass, every time.");

        Assert.Equal("Mags:", opening.Label);
        Assert.Equal(["This is opinion, so no query is needed."], opening.Held);
    }

    [Fact]
    public void At_ATextOpeningWithNoReasoning_GivesNone()
    {
        var opening = Reasoning.At("The Cutlass, every time. Mags: no query for that.");

        Assert.Null(opening.Label);
        Assert.Empty(opening.Held);
    }
}
