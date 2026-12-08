namespace Mags.Voice.Speaking;

/// <summary>How work done with the speaker's voice ended: the clips' making or the test speech.</summary>
public enum SpeakerWorkEnd
{
    /// <summary>Every step was done.</summary>
    Done,

    /// <summary>Its cancel, or a press for the test speech, stopped it.</summary>
    Cancelled,

    /// <summary>The speaking voice is not loaded.</summary>
    NoVoice,

    /// <summary>A step failed, which the log says by the failure's type.</summary>
    Failed,

    /// <summary>The speaker is not running, or exited first.</summary>
    Stopped,
}
