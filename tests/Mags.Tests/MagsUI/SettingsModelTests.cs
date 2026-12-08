using Mags.Protocol;
using MagsUI;
using Mags.Tests.Voice;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class SettingsModelTests
{
    private static readonly AppMessage.SetupState NotSeen = new(
        Seen: false, VoiceFiles: true, PushToTalk: false, Speaking: false, AnthropicKey: true, GameData: false, Overlay: false);

    private readonly SettingsModel _model = new(new StatusModel(), new FakeKeyStore());

    [Fact]
    public void Current_LeavingTheAnthropicKeyPage_ClearsItsField()
    {
        _model.Show(SettingsPage.AnthropicKey);
        _model.AnthropicKey.Key = "sk-ant-typed-but-not-kept";

        _model.Show(SettingsPage.General);

        Assert.Equal("", _model.AnthropicKey.Key);
    }

    [Fact]
    public void WindowClosed_ClearsTheAnthropicKeyField()
    {
        _model.Show(SettingsPage.AnthropicKey);
        _model.AnthropicKey.Key = "sk-ant-typed-but-not-kept";

        _ = _model.WindowClosed();

        Assert.Equal("", _model.AnthropicKey.Key);
    }

    [Fact]
    public void ShowSetup_ShowsWhetherTheAnthropicKeyIsSet()
    {
        _model.ShowSetup(NotSeen);

        Assert.StartsWith("A key is set", _model.AnthropicKey.StateText, StringComparison.Ordinal);
    }

    [Fact]
    public void Pages_InTheOrderOfAdr0047()
    {
        Assert.Equal(Enum.GetValues<SettingsPage>(), _model.Pages.Select(page => page.Page));
        Assert.Same(_model.SettingUp, _model.Current);
    }

    [Fact]
    public void ShowSetup_NotSeen_StartsTheWalkOnTheOverview()
    {
        _model.ShowSetup(NotSeen);

        Assert.True(_model.Walking);
        Assert.True(_model.ShowsWalk);
    }

    [Fact]
    public void ShowSetup_Seen_OffersNoWalkAndOwesNothing()
    {
        _model.ShowSetup(NotSeen with { Seen = true });

        Assert.False(_model.Walking);
        Assert.False(_model.WindowClosed());
    }

    [Fact]
    public void Next_EachStepInTurn_EndsOnTheOverviewAndEndsTheWalk()
    {
        _model.ShowSetup(NotSeen);
        var shown = new List<SettingsPage>();

        do
        {
            _model.Next.Execute(null);
            shown.Add(_model.Current.Page);
        }
        while (_model.Current.Page != SettingsPage.SettingUp);

        Assert.Equal(
            [SettingsPage.VoiceFiles, SettingsPage.PushToTalk, SettingsPage.VoiceChat, SettingsPage.Speaking, SettingsPage.AnthropicKey, SettingsPage.GameData, SettingsPage.Overlay, SettingsPage.SettingUp],
            shown);
        Assert.False(_model.Walking);
    }

    [Fact]
    public void Skip_OnAStep_OpensTheNextStep()
    {
        _model.ShowSetup(NotSeen);
        _model.Show(SettingsPage.Speaking);

        _model.Skip.Execute(null);

        Assert.Equal(SettingsPage.AnthropicKey, _model.Current.Page);
        Assert.True(_model.ShowsWalk);
    }

    [Fact]
    public void ShowsWalk_APageNotAStepDuringTheWalk_IsFalse()
    {
        _model.ShowSetup(NotSeen);

        _model.Show(SettingsPage.General);

        Assert.True(_model.Walking);
        Assert.False(_model.ShowsWalk);
    }

    [Fact]
    public void WindowClosed_AfterANotSeenState_OwesSetupSeenOnceAndEndsTheWalk()
    {
        _model.ShowSetup(NotSeen);

        Assert.True(_model.WindowClosed());
        Assert.False(_model.Walking);
        Assert.False(_model.WindowClosed());
    }

    [Fact]
    public void ShowSetup_NotSeenAgainAfterTheWalk_OwesSetupSeenWithoutAWalk()
    {
        _model.ShowSetup(NotSeen);
        _model.WindowClosed();

        _model.ShowSetup(NotSeen);

        Assert.False(_model.Walking);
        Assert.True(_model.WindowClosed());
    }

    [Fact]
    public void Step_Open_ShowsItsPage()
    {
        _model.SettingUp.Steps.Single(step => step.Page == SettingsPage.GameData).Open.Execute(null);

        Assert.Equal(SettingsPage.GameData, _model.Current.Page);
    }

    [Fact]
    public void Steps_NoState_AreNotKnownYet()
    {
        Assert.All(_model.SettingUp.Steps, step => Assert.Equal(StepModel.Unknown, step.State));
        Assert.All(_model.SettingUp.Steps, step => Assert.False(step.ShowsWithout));
    }

    [Fact]
    public void Steps_AState_ShowEachDoneOrNotAndVoiceChatToCheck()
    {
        _model.ShowSetup(NotSeen);

        var steps = _model.SettingUp.Steps.ToDictionary(step => step.Page);
        Assert.Equal(("Done", false), (steps[SettingsPage.VoiceFiles].State, steps[SettingsPage.VoiceFiles].ShowsWithout));
        Assert.Equal(("Not done", true), (steps[SettingsPage.PushToTalk].State, steps[SettingsPage.PushToTalk].ShowsWithout));
        Assert.Equal(("Check it in your chat", true), (steps[SettingsPage.VoiceChat].State, steps[SettingsPage.VoiceChat].ShowsWithout));
        Assert.Equal("Without one: no spoken command or question.", steps[SettingsPage.PushToTalk].Without);
    }

    [Fact]
    public void ShowSetup_NullAfterAState_StepsAreNotKnownAgain()
    {
        _model.ShowSetup(NotSeen);

        _model.ShowSetup(null);

        Assert.All(_model.SettingUp.Steps.Where(step => step.Page != SettingsPage.VoiceChat), step => Assert.Equal(StepModel.Unknown, step.State));
    }
}
