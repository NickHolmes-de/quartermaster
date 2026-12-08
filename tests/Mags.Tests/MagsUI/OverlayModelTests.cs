using Mags.Protocol;
using MagsUI;

namespace Mags.Tests.MagsUI;

public sealed class OverlayModelTests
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
        Assert.Equal(text, OverlayModel.Text(activity));
    }

    [Fact]
    public void Text_NoState_SaysNotConnected()
    {
        Assert.Equal("Not connected", OverlayModel.Text(null));
    }

    [Fact]
    public void Show_ChangedState_RaisesTheReading()
    {
        var model = new OverlayModel();
        var raised = new List<string?>();
        model.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        model.Show(new AppMessage.AppState(new AppActivity.Waiting()));
        model.Show(new AppMessage.AppState(new AppActivity.Waiting()));

        Assert.Equal([nameof(OverlayModel.Reading)], raised);
        Assert.Equal("Waiting for the game", model.Reading);
    }
}
