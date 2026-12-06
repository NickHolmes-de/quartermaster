using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.Voice;

public sealed class SpeakerLabelTests
{
    [Theory]
    [InlineData("Mags: The Super Hornet's plant is stock.", "Mags:", "The Super Hornet's plant is stock.")]
    [InlineData("**Mags:** The Super Hornet's plant is stock.", "Mags:", "The Super Hornet's plant is stock.")]
    [InlineData("  mags : The Super Hornet's plant is stock.", "mags :", "The Super Hornet's plant is stock.")]
    [InlineData("Mags here. The Super Hornet's plant is stock.", "Mags here.", "The Super Hornet's plant is stock.")]
    [InlineData("Mags here — the Super Hornet's plant is stock.", "Mags here —", "the Super Hornet's plant is stock.")]
    [InlineData("This is Mags. The Super Hornet's plant is stock.", "This is Mags.", "The Super Hornet's plant is stock.")]
    [InlineData("**Mags** here. The Super Hornet's plant is stock.", "Mags here.", "The Super Hornet's plant is stock.")]
    [InlineData("*Mags here*. The Super Hornet's plant is stock.", "Mags here.", "The Super Hornet's plant is stock.")]
    [InlineData("_Mags_: The Super Hornet's plant is stock.", "Mags:", "The Super Hornet's plant is stock.")]
    [InlineData("This is **Mags**. The Super Hornet's plant is stock.", "This is Mags.", "The Super Hornet's plant is stock.")]
    [InlineData("Mags here\n\nThe Super Hornet's plant is stock.", "Mags here", "The Super Hornet's plant is stock.")]
    [InlineData("Mags here.", "Mags here.", "")]
    public void AtAndOff_ALabelOpeningTheText_IsFound_AndTakenOff(string text, string label, string rest)
    {
        Assert.Equal(label, SpeakerLabel.At(text));
        Assert.Equal(rest, SpeakerLabel.Off(text));
    }

    [Theory]
    [InlineData("Mags keeps the books, and the charts.")]
    [InlineData("I'm Mags, and I keep the books.")]
    [InlineData("The Super Hornet's plant is stock. Mags: out.")]
    [InlineData("Magsfield is not on my charts.")]
    [InlineData("")]
    public void AtAndOff_TextOpeningWithNoLabel_IsLeftAsItIs(string text)
    {
        Assert.Null(SpeakerLabel.At(text));
        Assert.Equal(text, SpeakerLabel.Off(text));
    }
}
