using Mags.Protocol;
using MagsUI;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class PushToTalkModelTests
{
    private readonly StatusModel _settings = new();
    private readonly ActionModel _actions = new();
    private readonly PushToTalkModel _model;
    private readonly List<ButtonMode> _picks = [];
    private readonly List<ButtonMode> _clears = [];

    public PushToTalkModelTests()
    {
        _model = new PushToTalkModel(_settings, _actions);
        _model.PickRequested += _picks.Add;
        _model.ClearRequested += _clears.Add;
        _settings.Show(new AppMessage.SettingsState(Callouts: true, Debriefs: true, StartWithWindows: false, GameFolder: null, GameFolderProblem: null, PrivateButton: "Right Ctrl", SharedButton: null, Overlay: false));
    }

    [Fact]
    public void Show_TheSettings_NamesEachButtonOrThatNoneIsPicked()
    {
        Assert.Equal(("Right Ctrl", "Not picked"), (_model.PrivateText, _model.SharedText));
        Assert.True(_model.HasPrivate);
        Assert.False(_model.HasShared);
    }

    [Fact]
    public void Pick_AsksForTheModeAndSaysWhatToPressWhileItRuns()
    {
        _model.PickShared.Execute(null);
        _actions.Show(new AppMessage.ActionStarted(1, ActionKind.PickButton));

        Assert.Equal([ButtonMode.Shared], _picks);
        Assert.True(_model.Picking);
        Assert.False(_model.CanPick);
        Assert.StartsWith("Press the shared button now", _model.PressText, StringComparison.Ordinal);
    }

    [Fact]
    public void Pick_WhileAnActionRuns_AsksNothing()
    {
        _actions.Show(new AppMessage.ActionStarted(1, ActionKind.Downloads));

        _model.PickPrivate.Execute(null);

        Assert.Empty(_picks);
    }

    [Fact]
    public void Clear_AsksForTheMode()
    {
        _model.ClearPrivate.Execute(null);

        Assert.Equal([ButtonMode.Private], _clears);
    }

    [Fact]
    public void EndText_APressKeptOnAKeyBoundInTheGame_NamesItAndTheAction()
    {
        _model.PickPrivate.Execute(null);
        _actions.Show(new AppMessage.ActionStarted(1, ActionKind.PickButton));
        _model.ShowHeard(new AppMessage.ButtonHeard(ButtonMode.Private, "F4", null, "Cycle camera view"));
        _actions.Show(new AppMessage.ActionEnded(1, ActionKind.PickButton, ActionOutcome.Done));

        Assert.Equal("F4 is the private button. Note: it is bound in the game to Cycle camera view, so the game sees the press too.", _model.EndText);
    }

    [Fact]
    public void EndText_TheOtherModesButton_SaysItCantBeBoth()
    {
        _model.PickShared.Execute(null);
        _actions.Show(new AppMessage.ActionStarted(1, ActionKind.PickButton));
        _model.ShowHeard(new AppMessage.ButtonHeard(ButtonMode.Shared, "Right Ctrl", ButtonRefusal.OtherModesButton, null));
        _actions.Show(new AppMessage.ActionEnded(1, ActionKind.PickButton, ActionOutcome.Refused));

        Assert.Equal("Right Ctrl is the private button already, so it can't be both. Pick another.", _model.EndText);
    }

    [Fact]
    public void EndText_NothingPressed_SaysNoButtonWasPicked()
    {
        _actions.Show(new AppMessage.ActionStarted(1, ActionKind.PickButton));
        _actions.Show(new AppMessage.ActionEnded(1, ActionKind.PickButton, ActionOutcome.NothingPressed));

        Assert.Equal("Nothing was pressed in time, so no button was picked.", _model.EndText);
    }

    [Fact]
    public void EndText_TheWindowNotInFront_SaysToPickAgain()
    {
        _actions.Show(new AppMessage.ActionRefused(ActionKind.PickButton, ActionRefusal.WindowNotInFront));

        Assert.StartsWith("The pick did not start, since this window was not in front.", _model.EndText, StringComparison.Ordinal);
    }
}
