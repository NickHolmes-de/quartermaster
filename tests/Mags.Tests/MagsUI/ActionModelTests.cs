using Mags.Protocol;
using MagsUI;

namespace Mags.Tests.MagsUI;

public sealed class ActionModelTests
{
    private readonly ActionModel _model = new();

    [Fact]
    public void Show_Started_DisablesStartingAnother()
    {
        _model.Show(new AppMessage.ActionStarted(1, ActionKind.Downloads));

        Assert.Equal(ActionKind.Downloads, _model.Running);
        Assert.False(_model.CanStart);
    }

    [Fact]
    public void Show_ProgressOfTheActionRunning_ShowsItsShare()
    {
        _model.Show(new AppMessage.ActionStarted(1, ActionKind.Downloads));

        _model.Show(new AppMessage.ActionProgress(1, new ActionStep.Share(0.25)));
        _model.Show(new AppMessage.ActionProgress(2, new ActionStep.Share(0.75)));

        Assert.Equal(0.25, _model.Share);
    }

    [Fact]
    public void Show_EndOfTheActionRunning_EnablesStartingAndKeepsTheEnd()
    {
        _model.Show(new AppMessage.ActionStarted(1, ActionKind.Downloads));
        _model.Show(new AppMessage.ActionProgress(1, new ActionStep.Share(0.25)));

        _model.Show(new AppMessage.ActionEnded(1, ActionKind.Downloads, ActionOutcome.Cancelled));

        Assert.True(_model.CanStart);
        Assert.Null(_model.Share);
        Assert.Equal(new AppMessage.ActionEnded(1, ActionKind.Downloads, ActionOutcome.Cancelled), _model.LastEnded);
    }

    [Fact]
    public void Show_Refused_KeepsTheRefusalWithoutChangingWhatRuns()
    {
        _model.Show(new AppMessage.ActionStarted(1, ActionKind.Downloads));

        _model.Show(new AppMessage.ActionRefused(ActionKind.PickButton, ActionRefusal.AnotherRuns));

        Assert.Equal(ActionKind.Downloads, _model.Running);
        Assert.Equal(new AppMessage.ActionRefused(ActionKind.PickButton, ActionRefusal.AnotherRuns), _model.LastRefused);
    }

    [Fact]
    public void Cancel_WhileOneRuns_AsksToCancelItsId()
    {
        var asked = new List<int>();
        _model.CancelRequested += asked.Add;
        _model.Show(new AppMessage.ActionStarted(4, ActionKind.Downloads));

        _model.Cancel.Execute(null);

        Assert.Equal([4], asked);
    }

    [Fact]
    public void Cancel_NoneRuns_AsksNothing()
    {
        var asked = new List<int>();
        _model.CancelRequested += asked.Add;

        _model.Cancel.Execute(null);

        Assert.Empty(asked);
    }

    [Fact]
    public void Forget_WhileOneRuns_ShowsNoneRunning()
    {
        _model.Show(new AppMessage.ActionStarted(1, ActionKind.Downloads));

        _model.Forget();

        Assert.True(_model.CanStart);
        Assert.Null(_model.Running);
    }
}
