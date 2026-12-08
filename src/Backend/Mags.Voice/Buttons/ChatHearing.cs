namespace Mags.Voice.Buttons;

/// <summary>What the voice chat hears while a push-to-talk button is held (docs/voice-listening.md "The Two Modes").</summary>
public enum ChatHearing
{
    /// <summary>A shared press: the chat hears the player.</summary>
    Open,

    /// <summary>A private press, with the mute key down.</summary>
    Muted,

    /// <summary>A private press whose mute key was refused, so that no microphone opened and the chat was not muted.</summary>
    NotMuted,
}
