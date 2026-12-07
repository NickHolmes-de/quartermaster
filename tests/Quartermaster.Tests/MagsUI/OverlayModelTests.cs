using Mags.Protocol;
using MagsUI;

namespace Quartermaster.Tests.MagsUI;

public sealed class OverlayModelTests
{
    [Theory]
    [InlineData(AppActivity.Recording, "LIVE", "Recording · LIVE")]
    [InlineData(AppActivity.Recording, null, "Recording")]
    [InlineData(AppActivity.Waiting, null, "Waiting for the game")]
    [InlineData(AppActivity.LedgerProblem, null, "The ledger can't be written")]
    public void Text_AppState_SaysWhatTheAppIsDoing(AppActivity activity, string? channel, string text)
    {
        Assert.Equal(text, OverlayModel.Text(new AppState(activity, channel)));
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

        model.Show(new AppState(AppActivity.Waiting, null));
        model.Show(new AppState(AppActivity.Waiting, null));

        Assert.Equal([nameof(OverlayModel.Reading)], raised);
        Assert.Equal("Waiting for the game", model.Reading);
    }
}
