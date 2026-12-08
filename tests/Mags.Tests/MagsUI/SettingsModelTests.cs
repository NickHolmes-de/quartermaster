using Mags.Protocol;
using MagsUI;
using Mags.Tests.Voice;
using MagsUI.Pages;

namespace Mags.Tests.MagsUI;

public sealed class SettingsModelTests
{
    private static readonly AppMessage.SetupState NotSeen = new(
        Seen: false, GameTelemetry: false, VoiceFiles: true, PushToTalk: false, Speaking: false, AnthropicKey: true, GameData: false, Overlay: false);

    private static readonly AppMessage.SetupState AllDone = new(
        Seen: true, GameTelemetry: true, VoiceFiles: true, PushToTalk: true, Speaking: true, AnthropicKey: true, GameData: true, Overlay: true);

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
    public void Pages_InTheOrderOfAdr0050()
    {
        Assert.Equal(Enum.GetValues<SettingsPage>(), _model.Pages.Select(page => page.Page));
        Assert.Same(_model.StatusPage, _model.Current);
    }

    [Fact]
    public void ShowSetup_NotSeen_StartsTheWalkOnTheOverview()
    {
        _model.Opening(null);

        _model.ShowSetup(NotSeen);

        Assert.Same(_model.SettingUp, _model.Current);
        Assert.True(_model.Walking);
        Assert.True(_model.ShowsWalk);
    }

    [Fact]
    public void Opening_NoPageAndNoState_ShowsStatusAndChooses()
    {
        _model.Show(SettingsPage.General);

        _model.Opening(null);

        Assert.Same(_model.StatusPage, _model.Current);
        Assert.True(_model.Choosing);
    }

    [Fact]
    public void Opening_SeenWithAStepThatCountsLeft_ChoosesSettingUp()
    {
        _model.Opening(null);

        _model.ShowSetup(AllDone with { AnthropicKey = false });

        Assert.Same(_model.SettingUp, _model.Current);
        Assert.False(_model.Choosing);
        Assert.False(_model.Walking);
    }

    [Fact]
    public void Opening_SeenWithEveryStepThatCountsDone_ChoosesStatus()
    {
        _model.Show(SettingsPage.General);
        _model.Opening(null);

        // The overlay's hotkey does not count, and Voice Chat has no state.
        _model.ShowSetup(AllDone with { Overlay = false });

        Assert.Same(_model.StatusPage, _model.Current);
        Assert.False(_model.Choosing);
    }

    [Fact]
    public void Opening_AStateAlreadyKnown_ChoosesAtOnce()
    {
        _model.ShowSetup(AllDone with { GameData = false });

        _model.Opening(null);

        Assert.Same(_model.SettingUp, _model.Current);
        Assert.False(_model.Choosing);
    }

    [Fact]
    public void Opening_APageAsked_IsShownAndNeverReplacedByTheChoice()
    {
        _model.Opening(SettingsPage.Phrases);

        _model.ShowSetup(AllDone with { VoiceFiles = false });

        Assert.Equal(SettingsPage.Phrases, _model.Current.Page);
        Assert.False(_model.Choosing);
    }

    [Fact]
    public void Opening_APagePickedBeforeTheState_IsNotReplaced()
    {
        _model.Opening(null);
        _model.Show(SettingsPage.General);

        _model.ShowSetup(AllDone with { VoiceFiles = false });

        Assert.Equal(SettingsPage.General, _model.Current.Page);
    }

    [Fact]
    public void Opening_ALaterState_ChoosesNothing()
    {
        _model.Opening(null);
        _model.ShowSetup(AllDone);

        _model.ShowSetup(AllDone with { PushToTalk = false });

        Assert.Same(_model.StatusPage, _model.Current);
    }

    [Fact]
    public void Opening_TheLinkDroppedBeforeAnyState_ChoosesFromTheNextOne()
    {
        _model.Opening(null);
        _model.ShowSetup(null);

        _model.ShowSetup(AllDone with { Speaking = false });

        Assert.Same(_model.SettingUp, _model.Current);
    }

    [Theory]
    [InlineData(true, true, true, true, true, true, 0)]
    [InlineData(false, true, true, true, true, true, 1)]
    [InlineData(true, false, true, true, true, true, 1)]
    [InlineData(false, false, false, false, false, false, 6)]
    public void StepsLeft_CountsOnlyTheStepsThatCount(bool telemetry, bool voiceFiles, bool pushToTalk, bool speaking, bool key, bool gameData, int left)
    {
        var state = new AppMessage.SetupState(Seen: true, telemetry, voiceFiles, pushToTalk, speaking, key, gameData, Overlay: false);

        Assert.Equal(left, SettingUpModel.StepsLeft(state));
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
        _model.Opening(null);
        _model.ShowSetup(NotSeen);
        var shown = new List<SettingsPage>();

        do
        {
            _model.Next.Execute(null);
            shown.Add(_model.Current.Page);
        }
        while (_model.Current.Page != SettingsPage.SettingUp);

        Assert.Equal(
            [SettingsPage.GameTelemetry, SettingsPage.VoiceFiles, SettingsPage.PushToTalk, SettingsPage.VoiceChat, SettingsPage.Speaking, SettingsPage.AnthropicKey, SettingsPage.GameData, SettingsPage.Overlay, SettingsPage.SettingUp],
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
        Assert.Equal(SettingsPage.GameTelemetry, _model.SettingUp.Steps[0].Page);
        Assert.Equal(("Not done", true), (steps[SettingsPage.GameTelemetry].State, steps[SettingsPage.GameTelemetry].ShowsWithout));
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
