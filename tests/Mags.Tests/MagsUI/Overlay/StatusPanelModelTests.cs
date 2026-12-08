using Mags.Protocol;
using MagsUI.Overlay;
using MagsUI.Pages;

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

        Assert.Equal([nameof(StatusPanelModel.Reading), nameof(StatusPanelModel.GameText), nameof(StatusPanelModel.LedgerText)], raised);
        Assert.Equal("Waiting for the game", model.Reading);
    }

    [Fact]
    public void Show_EachState_GivesTheStatusPagesWords()
    {
        var model = new StatusPanelModel();
        var activity = new AppActivity.Recording("LIVE", "4.10.0.12345");
        var telemetry = new AppMessage.TelemetryState(TelemetryService.Answering, new BuildOffer.ReadingsOnly(), Missing: false, Unreadable: false, SaysRestart: false);
        var voice = new AppMessage.VoiceState(new VoiceCondition.NoButtonPicked(), OffersTryAgain: false);

        model.Show(new AppMessage.AppState(activity));
        model.ShowTelemetry(telemetry);
        model.ShowVoice(voice);

        Assert.Equal(
            (StatusWords.Game(activity), StatusWords.Telemetry(telemetry), StatusWords.Offer(telemetry), StatusWords.Voice(voice), StatusWords.Ledger(activity)),
            (model.GameText, model.TelemetryText, model.OfferText, model.VoiceText, model.LedgerText));
        Assert.Equal("Running on LIVE, build 4.10.0.12345.", model.GameText);
    }

    [Fact]
    public void Show_NoStates_SaysEachIsNotKnown()
    {
        var model = new StatusPanelModel();
        model.Show(new AppMessage.AppState(new AppActivity.Waiting()));
        model.ShowVoice(new AppMessage.VoiceState(new VoiceCondition.Loading(), OffersTryAgain: false));

        model.Show(null);
        model.ShowTelemetry(null);
        model.ShowVoice(null);

        Assert.All([model.GameText, model.TelemetryText, model.OfferText, model.VoiceText, model.LedgerText], text => Assert.Equal(StatusWords.NotKnown, text));
    }

    [Fact]
    public void Whole_Changed_IsRaisedOnce()
    {
        var model = new StatusPanelModel();
        var raised = new List<string?>();
        model.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        model.Whole = true;
        model.Whole = true;

        Assert.Equal([nameof(StatusPanelModel.Whole)], raised);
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
