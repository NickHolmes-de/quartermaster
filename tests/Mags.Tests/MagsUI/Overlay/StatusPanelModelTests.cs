using Mags.Protocol;
using MagsUI.Overlay;

namespace Mags.Tests.MagsUI.Overlay;

public sealed class StatusPanelModelTests
{
    /// <summary>Each activity, with the reading it gives.</summary>
    public static TheoryData<AppActivity, string> Activities() => new()
    {
        { new AppActivity.Recording("LIVE", "4.10.0.12345"), "Recording · LIVE" },
        { new AppActivity.Recording(null, null), "Recording" },
        { new AppActivity.Waiting(), "Waiting for the game" },
        { new AppActivity.LedgerProblem(), "The ledger can't be written" },
    };

    [Theory]
    [MemberData(nameof(Activities))]
    public void Text_AppActivity_SaysWhatTheAppIsDoing(AppActivity activity, string text)
    {
        Assert.Equal(text, StatusPanelModel.Text(activity));
    }

    [Fact]
    public void Text_AChannelWithAControlCharacter_IsCleaned()
    {
        Assert.Equal("Recording · L?IVE", StatusPanelModel.Text(new AppActivity.Recording($"L{(char)0x1B}IVE", null)));
    }

    [Fact]
    public void Text_NoState_SaysNotConnected()
    {
        Assert.Equal("Not connected", StatusPanelModel.Text(null));
    }

    [Fact]
    public void Show_ChangedState_RaisesTheReading()
    {
        var model = new StatusPanelModel();
        var raised = new List<string?>();
        model.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        model.Show(new AppMessage.AppState(new AppActivity.Waiting()));
        model.Show(new AppMessage.AppState(new AppActivity.Waiting()));

        Assert.Equal([nameof(StatusPanelModel.Reading)], raised);
        Assert.Equal("Waiting for the game", model.Reading);
    }

    [Fact]
    public void Show_TheLedgerCantBeWritten_IsTheProblemTheAlwaysOnModeShows()
    {
        var model = new StatusPanelModel();

        model.Show(new AppMessage.AppState(new AppActivity.LedgerProblem()));
        Assert.True(model.LedgerProblem);

        model.Show(new AppMessage.AppState(new AppActivity.Recording("LIVE", null)));
        Assert.False(model.LedgerProblem);
    }
}
