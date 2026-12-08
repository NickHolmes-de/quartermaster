using Mags.Protocol;
using MagsUI.Link;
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

    [Fact]
    public void AppSaid_AGameWithTheGameInFront_ShowsTheOverlay()
    {
        var follower = new OverlayFollower(startedForOverlay: true);
        follower.LinkChanged(new Connected());

        follower.AppSaid(Game);
        follower.FrontChanged(gameOrOverlayInFront: true);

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
        follower.FrontChanged(gameOrOverlayInFront: true);

        follower.FrontChanged(gameOrOverlayInFront: false);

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
        follower.FrontChanged(gameOrOverlayInFront: true);

        follower.AppSaid(new AppMessage.OverlayState(On: false, ProcessId: 4242));

        Assert.False(follower.Following);
        Assert.False(follower.Shown);
    }

    [Fact]
    public void HotkeyPressed_WhileShown_HidesThenShowsTheOverlay()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.AppSaid(Game);
        follower.FrontChanged(gameOrOverlayInFront: true);

        follower.HotkeyPressed();
        Assert.False(follower.Shown);

        follower.HotkeyPressed();
        Assert.True(follower.Shown);
    }

    [Fact]
    public void HotkeyPressed_AnotherWindowInFront_HidesNothingForLater()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.AppSaid(Game);

        follower.HotkeyPressed();
        follower.FrontChanged(gameOrOverlayInFront: true);

        Assert.True(follower.Shown);
    }

    [Fact]
    public void AppSaid_AnotherGameAfterAPress_ShowsTheOverlayAgainOnceInFront()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.AppSaid(Game);
        follower.FrontChanged(gameOrOverlayInFront: true);
        follower.HotkeyPressed();

        follower.AppSaid(new AppMessage.OverlayState(On: true, ProcessId: 5151));
        Assert.False(follower.Shown);
        follower.FrontChanged(gameOrOverlayInFront: true);

        Assert.True(follower.Shown);
    }

    [Fact]
    public void LinkChanged_TheAppGoes_HidesTheOverlay()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.LinkChanged(new Connected());
        follower.AppSaid(Game);
        follower.FrontChanged(gameOrOverlayInFront: true);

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
