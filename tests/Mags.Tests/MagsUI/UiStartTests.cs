using Mags.Protocol;
using MagsUI;

namespace Mags.Tests.MagsUI;

public sealed class UiStartTests
{
    [Fact]
    public void Parse_NoArguments_IsTheWindowActivatedOnTheOverview()
    {
        Assert.Equal(new UiStart(OverlayOnly: false, Page: null, Activate: true), UiStart.Parse([]));
    }

    [Fact]
    public void Parse_APageNotActivated_ReadsBoth()
    {
        Assert.Equal(
            new UiStart(OverlayOnly: false, Page: SettingsPage.VoiceChat, Activate: false),
            UiStart.Parse(["--page", "voiceChat", "--no-activate"]));
    }

    [Fact]
    public void Parse_Overlay_IsOverlayOnly()
    {
        Assert.True(UiStart.Parse(["--overlay"]).OverlayOnly);
    }

    [Theory]
    [InlineData("nowhere")]
    [InlineData("VoiceChat")]
    public void Parse_APageNoneHas_IsTheOverview(string name)
    {
        Assert.Null(UiStart.Parse(["--page", name]).Page);
    }

    [Fact]
    public void Parse_PageWithNoName_IsTheOverview()
    {
        Assert.Null(UiStart.Parse(["--page"]).Page);
    }
}
