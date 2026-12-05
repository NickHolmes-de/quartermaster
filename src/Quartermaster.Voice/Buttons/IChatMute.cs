using Quartermaster.Game.Input;

namespace Quartermaster.Voice.Buttons;

/// <summary>Holds the voice chat's push-to-mute key while a private press is held, so that a test stands in for <c>SendInput</c>.</summary>
public interface IChatMute
{
    /// <summary>Puts the mute key down, and says how that went (docs/voice-listening.md "Muting the Chat").</summary>
    ChatMuteOutcome Down();

    /// <summary>Lets the mute key up; nothing when it is not down.</summary>
    void Up();
}
