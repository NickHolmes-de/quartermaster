namespace Quartermaster.Voice.Phrases;

/// <summary>
/// A fixed phrase: a command spoken to the game, recognised on the PC, and the one action of the bindings table it
/// maps to (docs/voice.md "The First List", GAME-15).
/// </summary>
/// <param name="Phrase">The phrase, as the table writes it once normalised: <c>deploy landing gear</c>.</param>
/// <param name="Variants">The other ways of saying it that match, normalised too.</param>
/// <param name="ActionMap">The action's map, as <c>actionmaps.xml</c> names it: <c>spaceship_movement</c>.</param>
/// <param name="Action">The action, as <c>actionmaps.xml</c> names it: <c>v_deploy_landing_system</c>.</param>
/// <param name="Destructive">
/// Whether the action can't be undone and costs the player their ship, their seat or their life, so that it waits for
/// a confirmation (docs/voice.md "Destructive Actions").
/// </param>
public sealed record FixedPhrase(string Phrase, IReadOnlyList<string> Variants, string ActionMap, string Action, bool Destructive = false)
{
    /// <summary>The name the log and the LLM's tool know it by: <c>deploy_landing_gear</c>, made once.</summary>
    public string Name { get; } = Phrase.Replace(' ', '_');
}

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

/// <summary>
/// A phrase matched only as a whole utterance of its own, never as a part of one: a confirmation or one of the app's
/// own phrases (docs/voice.md "Destructive Actions", "The App's Own Phrases"). Nothing is sent to the game for it, and
/// none reaches the LLM.
/// </summary>
public sealed record WholePhrase(string Phrase, IReadOnlyList<string> Variants, WholePhraseKind Kind)
{
    /// <summary>The name the log knows it by: <c>mute_callouts</c>, made once.</summary>
    public string Name { get; } = Phrase.Replace(' ', '_');
}
