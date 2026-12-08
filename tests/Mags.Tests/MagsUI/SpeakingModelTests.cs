using Mags.Protocol;
using MagsUI;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class SpeakingModelTests
{
    private static readonly AppMessage.PlaybackDevices TwoDevices = new(
        [new PlaybackOption("{speakers}", "Speakers", IsDefault: true), new PlaybackOption("{mixer}", "Mixer input", IsDefault: false)],
        Picked: null);

    private readonly StatusModel _settings = new();
    private readonly ActionModel _actions = new();
    private readonly SpeakingModel _model;
    private readonly List<string?> _requested = [];
    private readonly List<string> _asked = [];

    public SpeakingModelTests()
    {
        _model = new SpeakingModel(_settings, _actions);
        _model.DeviceRequested += _requested.Add;
        _model.MakeClipsRequested += () => _asked.Add("makeClips");
        _model.TestSpeechRequested += () => _asked.Add("testSpeech");
    }

    [Fact]
    public void MakeClips_NothingRuns_AsksTheAppAndShowsTheShareWhileTheyAreMade()
    {
        _model.MakeClips.Execute(null);

        Assert.Equal(["makeClips"], _asked);

        _actions.Show(new AppMessage.ActionStarted(4, ActionKind.MakeClips));
        _actions.Show(new AppMessage.ActionProgress(4, new ActionStep.Share(0.25)));

        Assert.True(_model.MakingClips);
        Assert.False(_model.CanAct);
        Assert.Equal(25, _model.Percent);

        // Nothing else starts while one runs.
        _model.TestSpeech.Execute(null);

        Assert.Equal(["makeClips"], _asked);

        _actions.Show(new AppMessage.ActionEnded(4, ActionKind.MakeClips, ActionOutcome.Cancelled));

        Assert.False(_model.MakingClips);
        Assert.StartsWith("Stopped", _model.EndText, StringComparison.Ordinal);
    }

    [Fact]
    public void TestSpeech_Ended_SaysHow()
    {
        _model.TestSpeech.Execute(null);
        _actions.Show(new AppMessage.ActionStarted(5, ActionKind.TestSpeech));

        Assert.True(_model.TestingSpeech);

        _actions.Show(new AppMessage.ActionEnded(5, ActionKind.TestSpeech, ActionOutcome.Done));

        Assert.Equal(["testSpeech"], _asked);
        Assert.StartsWith("That was the test speech", _model.EndText, StringComparison.Ordinal);
    }

    [Fact]
    public void EndText_RefusedWithNoVoice_SaysWhereToGetIt()
    {
        _actions.Show(new AppMessage.ActionRefused(ActionKind.TestSpeech, ActionRefusal.VoiceNotLoaded));

        Assert.Contains("Voice Files", _model.EndText, StringComparison.Ordinal);
    }

    [Fact]
    public void ClipsText_FollowsTheSetupState()
    {
        Assert.Equal("", _model.ClipsText);

        _model.ShowSetup(new AppMessage.SetupState(Seen: true, GameTelemetry: true, VoiceFiles: true, PushToTalk: true, Speaking: false, AnthropicKey: true, GameData: true, Overlay: false));

        Assert.StartsWith("Some clips are missing", _model.ClipsText, StringComparison.Ordinal);

        _model.ShowSetup(new AppMessage.SetupState(Seen: true, GameTelemetry: true, VoiceFiles: true, PushToTalk: true, Speaking: true, AnthropicKey: true, GameData: true, Overlay: false));

        Assert.Equal("Every clip is made.", _model.ClipsText);
    }

    [Fact]
    public void ShowDevices_ListsWindowsDefaultFirstThenEachDeviceWithTheDefaultMarked()
    {
        _model.ShowDevices(TwoDevices);

        Assert.True(_model.DevicesKnown);
        Assert.Equal(
            [new DeviceChoice(null, SpeakingModel.WindowsDefault), new DeviceChoice("{speakers}", "Speakers (Windows' default)"), new DeviceChoice("{mixer}", "Mixer input")],
            _model.Devices);
        Assert.Equal(new DeviceChoice(null, SpeakingModel.WindowsDefault), _model.Selected);
        Assert.Equal("", _model.DeviceNote);
    }

    [Fact]
    public void Selected_AnotherDevice_AsksTheAppAndShowsWhatItAnswers()
    {
        _model.ShowDevices(TwoDevices);

        _model.Selected = new DeviceChoice("{mixer}", "Mixer input");

        Assert.Equal(["{mixer}"], _requested);
        Assert.Equal(SpeakingModel.WindowsDefault, _model.Selected?.Text);

        _model.ShowDevices(TwoDevices with { Picked = "{mixer}" });

        Assert.Equal("{mixer}", _model.Selected?.Id);

        _model.Selected = new DeviceChoice(null, SpeakingModel.WindowsDefault);

        Assert.Equal(["{mixer}", null], _requested);
    }

    [Fact]
    public void Selected_TheDeviceHeld_AsksNothing()
    {
        _model.ShowDevices(TwoDevices with { Picked = "{mixer}" });

        _model.Selected = new DeviceChoice("{mixer}", "Mixer input");

        Assert.Empty(_requested);
    }

    [Fact]
    public void ShowDevices_ThePickedOneMissing_SelectsNoneAndSaysWindowsDefaultPlays()
    {
        _model.ShowDevices(TwoDevices with { Picked = "{unplugged}" });

        Assert.Null(_model.Selected);
        Assert.Contains("not connected", _model.DeviceNote, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowDevices_NotListed_DisablesTheListAndSaysWhy()
    {
        _model.ShowDevices(new AppMessage.PlaybackDevices(null, null));

        Assert.False(_model.DevicesKnown);
        Assert.Empty(_model.Devices);
        Assert.Contains("can't be listed", _model.DeviceNote, StringComparison.Ordinal);

        _model.Selected = new DeviceChoice("{mixer}", "Mixer input");

        Assert.Empty(_requested);
    }

    [Fact]
    public void ShowDevices_Null_WaitsForTheApp()
    {
        _model.ShowDevices(TwoDevices);

        _model.ShowDevices(null);

        Assert.False(_model.DevicesKnown);
        Assert.Null(_model.Selected);
        Assert.Equal("", _model.DeviceNote);
    }

    [Fact]
    public void DebriefsOn_Flipped_AsksTheAppAndFollowsTheSettingsItSends()
    {
        var asked = new List<bool>();
        _settings.DebriefsRequested += asked.Add;
        _settings.Show(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null));

        _settings.DebriefsOn = false;

        Assert.Equal([false], asked);

        // The tray switched them back on: the switch follows, and asks nothing.
        _settings.Show(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: null, SharedButton: null));

        Assert.True(_settings.DebriefsOn);
        Assert.Equal([false], asked);
    }
}
