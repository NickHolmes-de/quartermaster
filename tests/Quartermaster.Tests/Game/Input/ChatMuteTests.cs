using Quartermaster.Game.Bindings;
using Quartermaster.Game.Input;
using Quartermaster.Logging;
using Quartermaster.Tests.Game.Bindings;
using Quartermaster.Tests.Voice;

namespace Quartermaster.Tests.Game.Input;

public sealed class ChatMuteTests : IDisposable
{
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly ActionBindings _bindings;
    private readonly FakeGameKeyboard _keyboard = new();

    public ChatMuteTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _bindings = ActionBindings.Merge(BindingSamples.Defaults, new Dictionary<ActionId, PlayerRebind>(), _log);
    }

    public void Dispose()
    {
        _log.Dispose();
        _logText.Dispose();
    }

    [Fact]
    public void Down_AFreeKey_SendsItDownAndUpOnce()
    {
        var mute = new ChatMute(_keyboard, () => _bindings, "f13");

        Assert.Equal(ChatMuteOutcome.Sent, mute.Down());
        mute.Up();
        mute.Up();

        Assert.Equal(["f13 down", "f13 up"], _keyboard.Sent.Select(step => step.ToString()));
    }

    [Fact]
    public void SettingsChatMute_AKeyTakenIntoUseWhileOneIsDown_LetsUpTheKeyThatWentDown()
    {
        var mute = new Quartermaster.App.SettingsChatMute(_keyboard, () => _bindings);
        mute.Use("f13");

        Assert.Equal(ChatMuteOutcome.Sent, mute.Down());
        mute.Use("f13");
        mute.Use("f14");
        mute.Up();
        Assert.Equal(ChatMuteOutcome.Sent, mute.Down());
        mute.Up();

        Assert.Equal(["f13 down", "f13 up", "f14 down", "f14 up"], _keyboard.Sent.Select(step => step.ToString()));
    }

    [Fact]
    public void Problem_IsNoneForAFreeKey_TheActionForABoundOne_AndUnsendableForAnUnknownName()
    {
        Assert.Null(ChatMute.Problem(_bindings, "f13"));
        Assert.Equal("v_view_cycle_fwd", Assert.IsType<KeyBoundInGame>(ChatMute.Problem(_bindings, "f4")?.Value).Action.Action.Name);
        Assert.IsType<KeyNotSendable>(ChatMute.Problem(_bindings, "no_such_key")?.Value);
    }

    [Fact]
    public void Down_AKeyBoundInTheGame_SendsNothing()
    {
        // The sample defaults bind f4 to cycling the camera view.
        var mute = new ChatMute(_keyboard, () => _bindings, "f4");

        Assert.Equal(ChatMuteOutcome.BoundInGame, mute.Down());
        mute.Up();

        Assert.Empty(_keyboard.Sent);
    }

    [Fact]
    public void Down_AKeyTheAppCantSend_IsRefused()
    {
        var mute = new ChatMute(_keyboard, () => _bindings, "f99");

        Assert.Equal(ChatMuteOutcome.Refused, mute.Down());
    }

    [Fact]
    public void Down_WindowsRefuses_IsRefusedAndSendsNoUp()
    {
        _keyboard.Refuse = true;
        var mute = new ChatMute(_keyboard, () => _bindings, "f13");

        Assert.Equal(ChatMuteOutcome.Refused, mute.Down());
        _keyboard.Refuse = false;
        mute.Up();

        Assert.Empty(_keyboard.Sent);
    }

    [Fact]
    public void BoundTo_AScanCode_FindsTheActionBoundToItsKey()
    {
        // f4's scan code; f13's is bound to nothing.
        var bound = GameKeys.BoundTo(_bindings, 0x3E, extended: false);

        Assert.Equal("v_view_cycle_fwd", bound?.Action.Name);
        Assert.Null(GameKeys.BoundTo(_bindings, 0x64, extended: false));
    }
}
