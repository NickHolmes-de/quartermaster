namespace Quartermaster.Voice.Buttons;

/// <summary>Who hears a command (docs/voice-listening.md "The Two Modes"): each mode has a button of its own.</summary>
public enum PushToTalkMode
{
    /// <summary>The voice chat is muted while the button is held, so that it does not hear the command.</summary>
    Private,

    /// <summary>The voice chat is left open, so that it hears the command.</summary>
    Shared,
}
