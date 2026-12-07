using Mags.Protocol;
using MagsUI;
using MagsUI.Link;

namespace Mags.Tests.MagsUI;

public sealed class OverlayFollowerTests
{
    [Fact]
    public void NothingLeft_StartedForTheOverlayAndConnected_WaitsForTheAppsWord()
    {
        var follower = new OverlayFollower(startedForOverlay: true);
        follower.LinkChanged(new Connected());

        Assert.False(follower.NothingLeft(windowOpen: false, new Connected()));
    }

    [Fact]
    public void AppSaid_Shown_ShowsTheOverlay()
    {
        var follower = new OverlayFollower(startedForOverlay: true);
        follower.LinkChanged(new Connected());

        follower.AppSaid(true);

        Assert.True(follower.Shown);
        Assert.False(follower.NothingLeft(windowOpen: false, new Connected()));
    }

    [Fact]
    public void AppSaid_HiddenToAUiStartedForTheOverlay_LeavesNothing()
    {
        var follower = new OverlayFollower(startedForOverlay: true);
        follower.LinkChanged(new Connected());

        follower.AppSaid(false);

        Assert.False(follower.Shown);
        Assert.True(follower.NothingLeft(windowOpen: false, new Connected()));
    }

    [Fact]
    public void LinkChanged_TheAppGoes_HidesTheOverlay()
    {
        var follower = new OverlayFollower(startedForOverlay: false);
        follower.LinkChanged(new Connected());
        follower.AppSaid(true);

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
        follower.AppSaid(true);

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

        follower.AppSaid(true);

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
