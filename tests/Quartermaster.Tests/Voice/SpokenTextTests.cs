using Quartermaster.Text;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Tests.Voice;

public sealed class SpokenTextTests
{
    [Theory]
    [InlineData(0, "zero")]
    [InlineData(7, "seven")]
    [InlineData(21, "twenty one")]
    [InlineData(100, "one hundred")]
    [InlineData(105, "one hundred and five")]
    [InlineData(845, "eight hundred and forty five")]
    [InlineData(1005, "one thousand and five")]
    [InlineData(12_400, "twelve thousand four hundred")]
    [InlineData(20_700, "twenty thousand seven hundred")]
    [InlineData(1_000_000, "one million")]
    [InlineData(2_500_312, "two million five hundred thousand three hundred and twelve")]
    [InlineData(-500, "minus five hundred")]
    public void Whole_WritesTheNumberInBritishWords(long number, string words) =>
        Assert.Equal(words, NumberWords.Whole(number));

    [Theory]
    [InlineData("three", "third")]
    [InlineData("twenty one", "twenty first")]
    [InlineData("twelve", "twelfth")]
    [InlineData("twenty", "twentieth")]
    [InlineData("ten", "tenth")]
    public void Ordinal_WritesTheOrdinal(string words, string ordinal) =>
        Assert.Equal(ordinal, NumberWords.Ordinal(words));

    [Theory]
    [InlineData("Profit 12,400 aUEC.", "Profit twelve thousand four hundred aUEC.")]
    [InlineData("in 0.6 hours", "in zero point six hours")]
    [InlineData("3rd of your last 10.", "third of your last ten.")]
    [InlineData("12% of the tank", "twelve percent of the tank")]
    [InlineData("Area18", "Area eighteen")]
    [InlineData("a loss of -500", "a loss of minus five hundred")]
    [InlineData("ARC-L1", "ARC L one")]
    public void ForVoice_WritesEveryFigureInWords(string text, string spoken) =>
        Assert.Equal(spoken, SpokenText.ForVoice(text));

    [Theory]
    [InlineData("Area １８ made ０.６, 3rd on ２０２６-１１-２８.", "Area made., third on.")]
    [InlineData("Area ١٨ made ٠.٦, 3rd on ٢٠٢٦-١١-٢٨.", "Area made., third on.")]
    public void ForVoice_AUnicodeDigit_IsReadAsNoFigure(string text, string spoken) =>
        Assert.Equal(spoken, SpokenText.ForVoice(text));

    [Theory]
    [InlineData("Your best run was on 2026-11-28 at Area18.", "Your best run was on the twenty eighth of November two thousand and twenty six at Area eighteen.")]
    [InlineData("In 2026-11 you made 12,400.", "In November two thousand and twenty six you made twelve thousand four hundred.")]
    [InlineData("Last there on 2026-02-01.", "Last there on the first of February two thousand and twenty six.")]
    [InlineData("Leap day 2028-02-29!", "Leap day the twenty ninth of February two thousand and twenty eight!")]
    public void ForVoice_WritesADateOrAMonthInWords(string text, string spoken) =>
        Assert.Equal(spoken, SpokenText.ForVoice(text));

    [Theory]
    [InlineData("On 2026-13-01.", "On two thousand and twenty six thirteen one.")]
    [InlineData("On 2026-02-30.", "On two thousand and twenty six two thirty.")]
    [InlineData("Month 2026-00.", "Month two thousand and twenty six zero.")]
    public void ForVoice_ReadsWhatIsNoRealDateAsItIs(string text, string spoken) =>
        Assert.Equal(spoken, SpokenText.ForVoice(text));

    [Fact]
    public void ForVoice_TakesOutGameThirteensCharactersAndSigns()
    {
        var text = "Hurston\u202E Dynamics & co #1 \u001B[2Jdone";

        var spoken = SpokenText.ForVoice(text);

        Assert.Equal("Hurston Dynamics and co one two Jdone", spoken);
        Assert.DoesNotContain('\u202E', spoken);
        Assert.DoesNotContain('\u001B', spoken);
    }

    [Theory]
    [InlineData("DRAK_Cutlass_Black", "Cutlass Black")]
    [InlineData("MISC_Prospector", "Prospector")]
    [InlineData("Cutlass_Black", "Cutlass Black")]
    [InlineData("\u2066ANVL_Hornet\u2069", "Hornet")]
    public void ShipName_DropsTheMakersCodeAndTheUnderscores(string shipClass, string name) =>
        Assert.Equal(name, SpokenText.ShipName(shipClass));

    [Fact]
    public void Name_CutsAtSixtyFourCharacters()
    {
        var name = SpokenText.Name(new string('a', 100) + "\u200B");

        Assert.Equal(GameText.LongestName, name.Length);
    }

    [Fact]
    public void Sentences_SplitsAtEachStop()
    {
        var sentences = SpokenText.Sentences("Contract run done. Profit twelve thousand! Well? ");

        Assert.Equal(["Contract run done.", "Profit twelve thousand!", "Well?"], sentences);
    }
}
