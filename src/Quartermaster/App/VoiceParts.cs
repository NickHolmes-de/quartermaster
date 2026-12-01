using Quartermaster.Game.Bindings;
using Quartermaster.Game.Input;
using Quartermaster.Voice.Audio;
using Quartermaster.Voice.Buttons;
using Quartermaster.Voice.Keys;
using Quartermaster.Voice.Llm;
using Quartermaster.Voice.Recognition;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.App;

/// <summary>
/// The devices voice reads and sends to, the speech-to-text and the voice that speaks, so that a test stands in for
/// Raw Input, the microphone, <c>SendInput</c>, <c>whisper.cpp</c>, the playback and sherpa-onnx (docs/voice.md
/// "Where the Code Lives").
/// </summary>
/// <param name="Keyboard">Sends the chat's mute key and the commands' presses, and says whether the game has the focus.</param>
/// <param name="Speech">Checks and loads the speech-to-text at each switch-on.</param>
/// <param name="Sound">Plays a Windows system sound, standing in for a clip that is missing.</param>
/// <param name="Keys">The cloud services' API keys, in Windows' Credential Manager.</param>
/// <param name="Output">The default playback device.</param>
/// <param name="Voice">Checks and loads the voice that speaks dynamic text.</param>
/// <param name="Llm">Anthropic's Messages API.</param>
internal sealed record VoiceParts(
    IButtonReader Reader,
    IMicrophone Microphone,
    IGameKeyboard Keyboard,
    ISpeechLoader Speech,
    Action<SystemSound> Sound,
    IKeyStore Keys,
    IAudioOutput Output,
    ISynthesisLoader Voice,
    ILlmClient Llm);

/// <summary>The Windows system sounds that stand in for a missing clip: <c>MessageBeep</c>'s.</summary>
internal enum SystemSound : uint
{
    /// <summary><c>MB_ICONQUESTION</c>, for a destructive command's question.</summary>
    Question = 0x20,

    /// <summary><c>MB_ICONEXCLAMATION</c>, for a command not sent or not understood.</summary>
    Warning = 0x30,
}

internal static class SystemSounds
{
    /// <summary>The system sound that stands in for the clip of a name: the question's for a question, else the warning's.</summary>
    public static SystemSound StandIn(string clip) => ClipTable.IsQuestion(clip) ? SystemSound.Question : SystemSound.Warning;
}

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
