using Mags.Protocol;
using MagsUI;
using MagsUI.Link;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class StatusModelTests
{
    private static readonly AppMessage.SettingsState Held = new(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null, Overlay: false);

    private readonly StatusModel _model = new();
    private readonly List<string> _asked = [];

    public StatusModelTests()
    {
        _model.CalloutsRequested += on => _asked.Add($"callouts {on}");
        _model.StartWithWindowsRequested += on => _asked.Add($"start with Windows {on}");
        _model.OverlayRequested += on => _asked.Add($"overlay {on}");
    }

    [Theory]
    [InlineData("reaching", false)]
    [InlineData("connected", false)]
    [InlineData("notRunning", true)]
    [InlineData("turnedAway", true)]
    public void ShowLink_ShowsTheBannerOnlyWhileTheLinkIsDown(string state, bool down)
    {
        LinkState link = state switch
        {
            "reaching" => new Reaching(),
            "connected" => new Connected(),
            "notRunning" => new NotRunning(),
            _ => new TurnedAway(RefusalReason.VersionDiffers, 17),
        };

        _model.ShowLink(link);

        Assert.Equal((link.Text, down), (_model.Status, _model.LinkDown));
    }

    [Fact]
    public void Show_TheAppsSettings_ShowsEachWithoutAskingForAChange()
    {
        _model.Show(Held with { StartWithWindows = true, GameFolder = @"D:\Games\StarCitizen\LIVE", Overlay = true });

        Assert.True(_model.Known);
        Assert.True(_model.CalloutsOn);
        Assert.True(_model.StartWithWindows);
        Assert.True(_model.Overlay);
        Assert.Equal(@"D:\Games\StarCitizen\LIVE", _model.GameFolderText);
        Assert.True(_model.HasGameFolder);
        Assert.Empty(_model.GameFolderNote);
        Assert.Empty(_asked);
    }

    [Fact]
    public void StartWithWindows_Flipped_AsksTheApp()
    {
        _model.Show(Held);

        _model.StartWithWindows = true;

        Assert.Equal(["start with Windows True"], _asked);
    }

    [Fact]
    public void Overlay_Flipped_AsksTheApp()
    {
        _model.Show(Held);

        _model.Overlay = true;

        Assert.Equal(["overlay True"], _asked);
    }

    [Fact]
    public void Show_NoFolder_SaysWhatIsUsed()
    {
        _model.Show(Held);

        Assert.Equal(StatusModel.NoGameFolder, _model.GameFolderText);
        Assert.False(_model.HasGameFolder);
    }

    [Fact]
    public void Show_AFolderNotUsed_SaysWhy()
    {
        _model.Show(Held with { GameFolder = @"\\host\share\LIVE", GameFolderProblem = GameFolderProblem.NotOnThisPc });

        Assert.Equal("This folder is not used: it is not on a drive of this PC.", _model.GameFolderNote);
    }

    [Fact]
    public void ShowGameFolderRefused_SaysWhyThePickWasNotKeptUntilTheFolderChanges()
    {
        _model.Show(Held);

        _model.ShowGameFolderRefused(GameFolderProblem.NotOnThisPc);

        Assert.Equal("The folder picked was not kept: it is not on a drive of this PC.", _model.GameFolderNote);

        _model.Show(Held with { GameFolder = @"D:\Games\StarCitizen\LIVE" });

        Assert.Empty(_model.GameFolderNote);
    }

    [Fact]
    public void ShowGameFolderRefused_AnotherSettingChanged_TheNoteStays()
    {
        _model.Show(Held);
        _model.ShowGameFolderRefused(GameFolderProblem.NotOnThisPc);

        _model.Show(Held with { StartWithWindows = true });

        Assert.Equal("The folder picked was not kept: it is not on a drive of this PC.", _model.GameFolderNote);
    }

    [Fact]
    public void ShowGameFolderNotSent_SaysNothingChanged()
    {
        _model.Show(Held);

        _model.ShowGameFolderNotSent();

        Assert.Equal(StatusModel.NotSent, _model.GameFolderNote);
    }

    [Fact]
    public void Forget_TheSettingsWaitForTheApp()
    {
        _model.Show(Held);

        _model.Forget();

        Assert.False(_model.Known);
    }

    [Fact]
    public void General_ClearAndAPick_AskTheAppForTheFolder()
    {
        var general = new GeneralModel(_model);
        var asked = new List<string?>();
        general.GameFolderRequested += asked.Add;

        general.GameFolderPicked(@"D:\Games\StarCitizen\LIVE");
        general.ClearGameFolder.Execute(null);

        Assert.Equal([@"D:\Games\StarCitizen\LIVE", null], asked);
    }
}
