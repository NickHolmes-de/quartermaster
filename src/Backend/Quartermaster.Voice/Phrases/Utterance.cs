namespace Quartermaster.Voice.Phrases;

/// <summary>The clip held no speech: its text was empty or only the model's noise markers.</summary>
internal sealed record NoSpeech;

/// <summary>Every part of the utterance matched a fixed phrase: its commands, in the order spoken.</summary>
public sealed record HeardCommands(IReadOnlyList<FixedPhrase> Phrases);

/// <summary>The whole utterance was a confirmation or one of the app's own phrases.</summary>
internal sealed record HeardWholePhrase(WholePhrase Phrase);

/// <summary>
/// A part of the utterance matched nothing, so that the whole text is handed on, for the LLM (docs/voice-commands.md
/// "Matching"). The text is held in memory only, until it is handed on, and is never logged (DATA-19).
/// </summary>
/// <param name="Parts">The count of parts it was split into, which the log may name.</param>
public sealed record Unmatched(string Text, int Parts)
{
    /// <summary>
    /// The button's release, as the clock's timestamp, so that the exchange is bounded from it
    /// (docs/voice-llm-checking.md "The Limits"); null when the text came from no clip.
    /// </summary>
    public long? ReleasedAt { get; init; }

    /// <summary>Never the text, so that a record printed by mistake can't put it in the log.</summary>
    public override string ToString() => $"Unmatched {{ Parts = {Parts} }}";
}

/// <summary>
/// What one push-to-talk clip said, once matched against the phrases (docs/voice-commands.md "Matching").
/// </summary>
public union Utterance(NoSpeech, HeardCommands, HeardWholePhrase, Unmatched);
