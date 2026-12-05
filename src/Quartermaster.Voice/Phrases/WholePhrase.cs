namespace Quartermaster.Voice.Phrases;

/// <summary>
/// A phrase matched only as a whole utterance of its own, never as a part of one: a confirmation or one of the app's
/// own phrases (docs/voice-commands.md "Destructive Actions", docs/voice-callouts.md "The App's Own Phrases"). Nothing
/// is sent to the game for it, and none reaches the LLM.
/// </summary>
public sealed record WholePhrase(string Phrase, IReadOnlyList<string> Variants, WholePhraseKind Kind)
{
    /// <summary>The name the log knows it by: <c>mute_callouts</c>, made once.</summary>
    public string Name { get; } = Phrase.Replace(' ', '_');
}
