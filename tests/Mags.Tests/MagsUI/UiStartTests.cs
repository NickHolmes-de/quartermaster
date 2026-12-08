using Mags.Protocol;
using MagsUI;

namespace Mags.Tests.MagsUI;

public sealed class UiStartTests
{
    [Fact]
    public void Parse_NoArguments_IsTheWindowActivatedOnTheOverview()
    {
        Assert.Equal(new UiStart(OverlayOnly: false, Page: null, Section: null, Activate: true), UiStart.Parse([]));
    }

    [Fact]
    public void Parse_Report_IsTheReportWindow()
    {
        Assert.Equal(new UiStart(OverlayOnly: false, Page: null, Section: null, Activate: true, Report: true), UiStart.Parse(["--report"]));
    }

    [Fact]
    public void Parse_ReportAndUnplaced_IsTheReportWindowAtTheUnplacedEntries()
    {
        Assert.True(UiStart.Parse(["--report", "--unplaced"]).Unplaced);
        Assert.False(UiStart.Parse(["--unplaced"]).Unplaced);
    }

    [Fact]
    public void Parse_APageNotActivated_ReadsBoth()
    {
        Assert.Equal(
            new UiStart(OverlayOnly: false, Page: SettingsPage.Audio, Section: null, Activate: false),
            UiStart.Parse(["--page", "audio", "--no-activate"]));
    }

    [Fact]
    public void Parse_APageAndASection_ReadsBoth()
    {
        Assert.Equal(
            new UiStart(OverlayOnly: false, Page: SettingsPage.KeyBindings, Section: KeySection.ChatMuteKey, Activate: true),
            UiStart.Parse(["--page", "keyBindings", "--section", "chatMuteKey"]));
    }

    [Theory]
    [InlineData("nowhere")]
    [InlineData("ChatMuteKey")]
    public void Parse_ASectionNoneHas_IsThePagesTop(string name)
    {
        Assert.Null(UiStart.Parse(["--page", "keyBindings", "--section", name]).Section);
    }

    [Fact]
    public void Parse_ASectionWithNoPage_IsDropped()
    {
        Assert.Null(UiStart.Parse(["--section", "pushToTalk"]).Section);
    }

    [Fact]
    public void Parse_Overlay_IsOverlayOnly()
    {
        Assert.True(UiStart.Parse(["--overlay"]).OverlayOnly);
    }

    [Theory]
    [InlineData("nowhere")]
    [InlineData("Audio")]
    [InlineData("speaking")]
    [InlineData("voiceChat")]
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
