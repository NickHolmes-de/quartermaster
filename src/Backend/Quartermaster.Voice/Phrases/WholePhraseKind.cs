namespace Quartermaster.Voice.Phrases;

/// <summary>What a phrase spoken as a whole utterance of its own asks of the app.</summary>
public enum WholePhraseKind
{
    /// <summary>Confirms the destructive command waiting.</summary>
    Confirm,

    /// <summary>Drops the destructive command waiting.</summary>
    Cancel,

    /// <summary>Silences the callouts and the debriefs until "callouts on" or the session's end.</summary>
    MuteCallouts,

    /// <summary>Ends the mute.</summary>
    CalloutsOn,

    /// <summary>The debrief of the last run closed this session, or of the session so far.</summary>
    Debrief,

    /// <summary>The debrief of the session so far.</summary>
    DebriefSession,
}
