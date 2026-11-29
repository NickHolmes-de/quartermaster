using Quartermaster.Game.Bindings;
using Quartermaster.Game.Input;
using Quartermaster.Voice.Audio;
using Quartermaster.Voice.Buttons;

namespace Quartermaster.App;

/// <summary>
/// The devices voice reads and sends to, so that a test stands in for Raw Input, the microphone and
/// <c>SendInput</c> (docs/voice.md "Where the Code Lives").
/// </summary>
/// <param name="Keyboard">Sends the chat's mute key.</param>
internal sealed record VoiceParts(IButtonReader Reader, IMicrophone Microphone, IGameKeyboard Keyboard);

/// <summary>
/// The chat's mute key for <see cref="Voice.PushToTalk"/>: a <see cref="ChatMute"/> on the key the settings name,
/// replaced at each switch-on, since the settings are read again then.
/// </summary>
internal sealed class SettingsChatMute(IGameKeyboard keyboard, Func<ActionBindings> bindings) : IChatMute
{
    private volatile ChatMute? _mute;

    /// <summary>Uses <paramref name="key"/>, the game's name of the mute key, from the next press on.</summary>
    public void Use(string key) => _mute = new ChatMute(keyboard, bindings, key);

    public MuteOutcome Down() => _mute?.Down() switch
    {
        ChatMuteOutcome.Sent => MuteOutcome.Sent,
        ChatMuteOutcome.BoundInGame => MuteOutcome.BoundInGame,
        _ => MuteOutcome.Refused,
    };

    public void Up() => _mute?.Up();
}
