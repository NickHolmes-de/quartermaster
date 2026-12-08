using Mags.Protocol;
using MagsUI;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class GameTelemetryModelTests
{
    private readonly ActionModel _actions = new();
    private readonly List<SettingsPage> _opened = [];
    private readonly GameTelemetryModel _model;

    public GameTelemetryModelTests() => _model = new GameTelemetryModel(_actions, _opened.Add);

    private static AppMessage.TelemetryState State(TelemetryService service, bool missing, bool saysRestart = false, bool unreadable = false) =>
        new(service, new BuildOffer.NotKnown(), missing, unreadable, saysRestart);

    [Fact]
    public void StateText_NothingSent_IsNotKnownAndOffersNothing()
    {
        Assert.Equal(StatusPageModel.NotKnown, _model.StateText);
        Assert.False(_model.Missing);
        Assert.False(_model.CanSwitchOn);
        Assert.False(_model.SaysRestart);
    }

    [Fact]
    public void Show_NoFolder_SaysSoAndOffersGeneralNotSwitchOn()
    {
        _model.Show(State(TelemetryService.NotKnown, missing: false));

        Assert.True(_model.NoFolder);
        Assert.False(_model.CanSwitchOn);
        Assert.StartsWith("No game folder is found", _model.StateText, StringComparison.Ordinal);

        _model.OpenGeneral.Execute(null);
        Assert.Equal([SettingsPage.General], _opened);
    }

    [Fact]
    public void Show_SomethingMissing_OffersSwitchOn()
    {
        _model.Show(State(TelemetryService.Off, missing: true));

        Assert.True(_model.CanSwitchOn);
        Assert.StartsWith("Not switched on", _model.StateText, StringComparison.Ordinal);
    }

    [Fact]
    public void Show_AnsweringWithALineMissing_SaysCommandsAreOffAndOffersSwitchOn()
    {
        _model.Show(State(TelemetryService.Answering, missing: true));

        Assert.True(_model.CanSwitchOn);
        Assert.Contains("no commands", _model.StateText, StringComparison.Ordinal);
    }

    [Fact]
    public void Show_UserCfgUnreadable_SaysSoAndOffersNoSwitchOn()
    {
        _model.Show(State(TelemetryService.Off, missing: false, unreadable: true));

        Assert.False(_model.Missing);
        Assert.False(_model.CanSwitchOn);
        Assert.Equal(GameTelemetryModel.UnreadableWords, _model.StateText);
    }

    [Fact]
    public void Show_AnsweringWithUserCfgUnreadable_SaysItCantBeRead()
    {
        _model.Show(State(TelemetryService.Answering, missing: false, unreadable: true));

        Assert.False(_model.CanSwitchOn);
        Assert.Contains("user.cfg can't be read", _model.StateText, StringComparison.Ordinal);
    }

    [Fact]
    public void Show_NothingMissing_IsSwitchedOnAndOffersNoSwitchOn()
    {
        _model.Show(State(TelemetryService.On, missing: false, saysRestart: true));

        Assert.False(_model.CanSwitchOn);
        Assert.True(_model.SaysRestart);
        Assert.StartsWith("Switched on", _model.StateText, StringComparison.Ordinal);
    }

    [Fact]
    public void SwitchOn_Offered_AsksTheAppOnce()
    {
        var asked = 0;
        _model.SwitchOnRequested += () => asked++;
        _model.Show(State(TelemetryService.Off, missing: true));

        _model.SwitchOn.Execute(null);

        Assert.Equal(1, asked);
    }

    [Fact]
    public void SwitchOn_WhileAnActionRuns_AsksNothing()
    {
        var asked = 0;
        _model.SwitchOnRequested += () => asked++;
        _model.Show(State(TelemetryService.Off, missing: true));
        _actions.Show(new AppMessage.ActionStarted(1, ActionKind.SwitchOnTelemetry));

        _model.SwitchOn.Execute(null);

        Assert.True(_model.Adding);
        Assert.Equal(0, asked);
    }

    [Fact]
    public void EndText_Done_SaysWhatWasAdded()
    {
        _actions.Show(new AppMessage.ActionStarted(1, ActionKind.SwitchOnTelemetry));
        _model.ShowAdded(new AppMessage.TelemetryAdded(Lines: 3, Variable: true));
        _actions.Show(new AppMessage.ActionEnded(1, ActionKind.SwitchOnTelemetry, ActionOutcome.Done));

        Assert.Equal("Added 3 lines to user.cfg and set the variable.", _model.EndText);
    }

    [Fact]
    public void EndText_NotWritten_SaysSo()
    {
        _actions.Show(new AppMessage.ActionStarted(1, ActionKind.SwitchOnTelemetry));
        _actions.Show(new AppMessage.ActionEnded(1, ActionKind.SwitchOnTelemetry, ActionOutcome.NotWritten));

        Assert.StartsWith("user.cfg or the variable could not be written", _model.EndText, StringComparison.Ordinal);
    }

    [Fact]
    public void EndText_RefusedForNoFolder_SaysSo()
    {
        _actions.Show(new AppMessage.ActionRefused(ActionKind.SwitchOnTelemetry, ActionRefusal.NoGameFolder));

        Assert.StartsWith("No game folder is found", _model.EndText, StringComparison.Ordinal);
    }

    [Fact]
    public void EndText_AnotherActionsEnd_IsEmpty()
    {
        _actions.Show(new AppMessage.ActionStarted(1, ActionKind.Downloads));
        _actions.Show(new AppMessage.ActionEnded(1, ActionKind.Downloads, ActionOutcome.Done));

        Assert.Equal("", _model.EndText);
    }

    [Fact]
    public void EndText_ASecondAdding_ForgetsTheFirstsLines()
    {
        _actions.Show(new AppMessage.ActionStarted(1, ActionKind.SwitchOnTelemetry));
        _model.ShowAdded(new AppMessage.TelemetryAdded(Lines: 3, Variable: true));
        _actions.Show(new AppMessage.ActionEnded(1, ActionKind.SwitchOnTelemetry, ActionOutcome.Done));

        _actions.Show(new AppMessage.ActionStarted(2, ActionKind.SwitchOnTelemetry));
        Assert.Equal("", _model.EndText);
        _actions.Show(new AppMessage.ActionEnded(2, ActionKind.SwitchOnTelemetry, ActionOutcome.Done));

        Assert.Equal("Done.", _model.EndText);
    }

    [Fact]
    public void Added_NoneReceived_SaysOnlyDone()
    {
        Assert.Equal("Done.", GameTelemetryModel.Added(null));
    }

    [Theory]
    [InlineData(0, false, "Nothing was missing.")]
    [InlineData(2, false, "Added 2 lines to user.cfg.")]
    [InlineData(1, false, "Added 1 line to user.cfg.")]
    [InlineData(4, true, "Added 4 lines to user.cfg and set the variable.")]
    [InlineData(0, true, "Set the variable.")]
    public void Added_SaysWhatWasWritten(int lines, bool variable, string text)
    {
        Assert.Equal(text, GameTelemetryModel.Added(new AppMessage.TelemetryAdded(lines, variable)));
    }
}
