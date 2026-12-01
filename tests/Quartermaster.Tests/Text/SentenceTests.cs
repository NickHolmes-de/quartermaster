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
    [InlineData('.', ' ', true)]
    [InlineData('!', '\n', true)]
    [InlineData('?', '\t', true)]
    [InlineData('.', 'x', false)]
    [InlineData(',', ' ', false)]
    public void EndsAt_IsAStopBeforeWhiteSpace(char current, char next, bool ends) =>
        Assert.Equal(ends, Sentence.EndsAt(current, next));

    [Theory]
    [InlineData("mining", "Mining")]
    [InlineData("", "")]
    public void Capital_UpperCasesTheFirstLetter(string word, string capital) =>
        Assert.Equal(capital, Sentence.Capital(word));
}
