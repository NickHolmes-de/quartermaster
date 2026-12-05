namespace Quartermaster.Voice.Llm;

/// <summary>One item of the state note: a field out of its normal band.</summary>
public readonly record struct StateNoteItem(StateNoteField Field, StateNoteBand Band)
{
    /// <summary>Its words in the note, from the fixed table; null for a pairing the note never holds, such as health <c>major</c>.</summary>
    public string? Phrase => StateNoteTable.Phrases.GetValueOrDefault(this);
}
