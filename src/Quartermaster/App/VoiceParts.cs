using Quartermaster.Game.Bindings;
using Quartermaster.Game.Input;
using Quartermaster.Voice.Audio;
using Quartermaster.Voice.Buttons;
using Quartermaster.Voice.Recognition;

namespace Quartermaster.App;

/// <summary>
/// The devices voice reads and sends to, and the speech-to-text, so that a test stands in for Raw Input, the
/// microphone, <c>SendInput</c> and <c>whisper.cpp</c> (docs/voice.md "Where the Code Lives").
/// </summary>
/// <param name="Keyboard">Sends the chat's mute key.</param>
/// <param name="Speech">Checks and loads the speech-to-text at each switch-on.</param>
internal sealed record VoiceParts(IButtonReader Reader, IMicrophone Microphone, IGameKeyboard Keyboard, ISpeechLoader Speech);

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
