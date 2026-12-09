using Mags.Protocol;
using MagsUI.Link;
using MagsUI.Native;
using MagsUI.Overlay;

namespace Mags.Tests.MagsUI.Overlay;

public sealed class OverlayFollowerTests
{
    [Fact]
    public void NothingLeft_StartedForTheOverlayAndConnected_WaitsForTheAppsWord()
    {
        var follower = new OverlayFollower(startedForOverlay: true);
        follower.LinkChanged(new Connected());

        Assert.False(follower.NothingLeft(windowOpen: false, new Connected()));
    }

    private static readonly AppMessage.OverlayState Game = new(On: true, ProcessId: 4242);

    private static readonly FrontWindow GameFront = new(Game: true, Overlay: false, GameMonitor: null);
    private static readonly FrontWindow OverlayFront = new(Game: false, Overlay: true, GameMonitor: null);
    private static readonly FrontWindow OtherFront = new(Game: false, Overlay: false, GameMonitor: null);

    [Fact]
    public void AppSaid_AGameWithTheGameInFront_ShowsTheOverlay()
    {
        var follower = new OverlayFollower(startedForOverlay: true);
        follower.LinkChanged(new Connected());

        follower.AppSaid(Game);
        follower.FrontChanged(GameFront);

        Assert.Equal(4242, follower.GameProcess);
        Assert.True(follower.Shown);
        Assert.False(follower.NothingLeft(windowOpen: false, new Connected()));
    }

    [Fact]
    public void FrontChanged_AnotherWindowInFront_HidesTheOverlayAndKeepsTheProcess()
    {
        var follower = new OverlayFollower(startedForOverlay: true);
        follower.LinkChanged(new Connected());
        follower.AppSaid(Game);
        follower.FrontChanged(GameFront);

        follower.FrontChanged(OtherFront);

        Assert.False(follower.Shown);
        Assert.True(follower.Following);
        Assert.False(follower.NothingLeft(windowOpen: false, new Connected()));
    }

    [Fact]
    public void AppSaid_NoGameToAUiStartedForTheOverlay_LeavesNothing()
    {
        var follower = new OverlayFollower(startedForOverlay: true);
        follower.LinkChanged(new Connected());

        follower.AppSaid(new AppMessage.OverlayState(On: true, ProcessId: null));

        Assert.False(follower.Shown);
        Assert.True(follower.NothingLeft(windowOpen: false, new Connected()));
    }

    [Fact]
    public void AppSaid_SwitchOffWithAGame_FollowsNothing()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.AppSaid(Game);
        follower.FrontChanged(GameFront);

        follower.AppSaid(new AppMessage.OverlayState(On: false, ProcessId: 4242));

        Assert.False(follower.Following);
        Assert.False(follower.Shown);
    }

    [Fact]
    public void WatchFailed_TheGameInFront_HidesTheOverlayUntilAWatchSaysSo()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.AppSaid(Game);
        follower.FrontChanged(GameFront);

        follower.WatchFailed();

        Assert.False(follower.Shown);
        Assert.True(follower.FrontUnwatched);
        Assert.Equal(ModeChange.None, follower.HotkeyPressed());

        follower.FrontChanged(GameFront);

        Assert.True(follower.Shown);
        Assert.False(follower.FrontUnwatched);
    }

    [Fact]
    public void WatchFailed_InTheMode_ClosesIt()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.AppSaid(Game);
        follower.FrontChanged(GameFront);
        follower.HotkeyPressed();

        follower.WatchFailed();

        Assert.False(follower.Interactive);
        Assert.False(follower.Shown);
    }

    [Fact]
    public void AppSaid_AnotherGameAfterWatchFailed_ForgetsTheFailure()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.AppSaid(Game);
        follower.WatchFailed();

        follower.AppSaid(new AppMessage.OverlayState(On: true, ProcessId: 4343));

        Assert.False(follower.FrontUnwatched);
    }

    [Fact]
    public void AppSaid_SwitchOffAndOnAfterWatchFailed_ForgetsTheFailure()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.AppSaid(Game);
        follower.WatchFailed();

        follower.AppSaid(new AppMessage.OverlayState(On: false, ProcessId: 4242));
        follower.AppSaid(Game);

        Assert.False(follower.FrontUnwatched);
    }

    [Fact]
    public void HotkeyPressed_WhileShown_OpensThenClosesTheMode()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.AppSaid(Game);
        follower.FrontChanged(GameFront);

        Assert.Equal(ModeChange.Opened, follower.HotkeyPressed());
        Assert.True(follower.Interactive);
        Assert.True(follower.Shown);

        Assert.Equal(ModeChange.Closed, follower.HotkeyPressed());
        Assert.False(follower.Interactive);
        Assert.True(follower.Shown);
    }

    [Fact]
    public void HotkeyPressed_AnotherWindowInFront_OpensNothingForLater()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.AppSaid(Game);

        Assert.Equal(ModeChange.None, follower.HotkeyPressed());
        follower.FrontChanged(GameFront);

        Assert.False(follower.Interactive);
        Assert.True(follower.Shown);
    }

    [Fact]
    public void HotkeyPressed_NoGame_DoesNothing()
    {
        var follower = new OverlayFollower(startedForOverlay: false);

        Assert.Equal(ModeChange.None, follower.HotkeyPressed());
        Assert.False(follower.Interactive);
    }

    [Fact]
    public void FrontChanged_TheGameStillInFrontAsTheModeOpens_KeepsTheMode()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.AppSaid(Game);
        follower.FrontChanged(GameFront);
        follower.HotkeyPressed();

        follower.FrontChanged(GameFront);
        follower.FrontChanged(OverlayFront);

        Assert.True(follower.Interactive);
    }

    [Fact]
    public void FrontChanged_AnotherWindowInTheMode_ClosesItAndHidesTheOverlay()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.AppSaid(Game);
        follower.FrontChanged(GameFront);
        follower.HotkeyPressed();
        follower.FrontChanged(OverlayFront);

        follower.FrontChanged(OtherFront);

        Assert.False(follower.Interactive);
        Assert.False(follower.Shown);
    }

    [Fact]
    public void FrontChanged_TheGameAfterTheOverlayInTheMode_ClosesItAndKeepsTheOverlayShown()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.AppSaid(Game);
        follower.FrontChanged(GameFront);
        follower.HotkeyPressed();
        follower.FrontChanged(OverlayFront);

        follower.FrontChanged(GameFront);

        Assert.False(follower.Interactive);
        Assert.True(follower.Shown);
    }

    [Fact]
    public void ModeRefused_TheOverlayCouldNotTakeTheFront_ClosesTheModeAndKeepsTheOverlayShown()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.AppSaid(Game);
        follower.FrontChanged(GameFront);
        follower.HotkeyPressed();

        follower.ModeRefused();

        Assert.False(follower.Interactive);
        Assert.True(follower.Shown);
        Assert.Equal(ModeChange.Opened, follower.HotkeyPressed());
    }

    [Fact]
    public void AppSaid_TheGameStopsInTheMode_ClosesIt()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.AppSaid(Game);
        follower.FrontChanged(GameFront);
        follower.HotkeyPressed();

        follower.AppSaid(new AppMessage.OverlayState(On: true, ProcessId: null));

        Assert.False(follower.Interactive);
        Assert.Equal(ModeChange.None, follower.HotkeyPressed());
    }

    [Fact]
    public void LinkChanged_TheAppGoesInTheMode_ClosesIt()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.LinkChanged(new Connected());
        follower.AppSaid(Game);
        follower.FrontChanged(GameFront);
        follower.HotkeyPressed();

        follower.LinkChanged(new NotRunning());

        Assert.False(follower.Interactive);
    }

    [Fact]
    public void LinkChanged_TheAppGoes_HidesTheOverlay()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.LinkChanged(new Connected());
        follower.AppSaid(Game);
        follower.FrontChanged(GameFront);

        follower.LinkChanged(new NotRunning());

        Assert.False(follower.Shown);
        Assert.True(follower.NothingLeft(windowOpen: false, new NotRunning()));
    }

    [Fact]
    public void NothingLeft_WindowOpen_IsFalse()
    {
        var follower = new OverlayFollower(startedForOverlay: false);

        Assert.False(follower.NothingLeft(windowOpen: true, new NotRunning()));
    }

    [Fact]
    public void NothingLeft_WindowClosedWithTheOverlayHidden_IsTrue()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.LinkChanged(new Connected());

        Assert.True(follower.NothingLeft(windowOpen: false, new Connected()));
    }

    [Fact]
    public void NothingLeft_StartedForTheOverlayBeforeTheFirstTry_IsFalse()
    {
        var follower = new OverlayFollower(startedForOverlay: true);

        Assert.False(follower.NothingLeft(windowOpen: false, new Reaching()));
    }

    [Fact]
    public void CloseAsked_TheOverlayShownAndConnected_HidesItAndLeavesNothingOnceTheWindowCloses()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.LinkChanged(new Connected());
        follower.AppSaid(Game);

        follower.CloseAsked();

        Assert.False(follower.Shown);
        Assert.True(follower.Closing);
        Assert.False(follower.NothingLeft(windowOpen: true, new Connected()));
        Assert.True(follower.NothingLeft(windowOpen: false, new Connected()));
    }

    [Fact]
    public void CloseAsked_StartedForTheOverlayBeforeTheAppsWord_LeavesNothing()
    {
        var follower = new OverlayFollower(startedForOverlay: true);
        follower.LinkChanged(new Connected());

        follower.CloseAsked();

        Assert.True(follower.NothingLeft(windowOpen: false, new Connected()));
    }

    [Fact]
    public void AppSaid_ShownAfterCloseAsked_KeepsTheOverlayHidden()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.CloseAsked();

        follower.AppSaid(Game);

        Assert.False(follower.Shown);
    }

    [Fact]
    public void NothingLeft_StartedForTheOverlayAndTurnedAway_IsTrue()
    {
        var follower = new OverlayFollower(startedForOverlay: true);
        follower.LinkChanged(new TurnedAway(RefusalReason.VersionDiffers, 4));

        Assert.True(follower.NothingLeft(windowOpen: false, new TurnedAway(RefusalReason.VersionDiffers, 4)));
    }
}
