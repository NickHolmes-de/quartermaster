using System.Text.Json.Serialization;

namespace Mags.Voice.Llm;

/// <summary>
/// The allow-list's records written in code (DATA-13, docs/voice-llm-allow-list.md "The Allow-List"): a debrief's
/// figures, a refused call's reason, and the state note and the situation of the first message. <see cref="LlmJson"/>,
/// the source-generated context that writes them, knows only these records, so that a field not in them has no way into
/// a request. A <c>query</c>'s result is the views' columns, written by <see cref="StoreQueryTool"/>. Every figure is a
/// string, rounded as it is to be spoken (<see cref="Figures"/>), and every name from the game is a <see
/// cref="GameName"/>, cleaned and cut at 64 characters. A field is added only by a commit that adds it here and to the
/// table in <c>docs/voice-llm-allow-list.md</c> together.
/// </summary>
public static class LlmAllowList
{
    /// <summary>
    /// The state note for the first message (docs/voice-llm-state-note.md "The State Note"): built only from the
    /// fields' and bands' enums, its sentence from <see cref="StateNoteTable"/>'s fixed words, cut at 200 characters
    /// with ", and more.", holding no number and no text from the game; null with nothing out of its normal band.
    /// </summary>
    public static string? StateNote(IEnumerable<StateNoteItem> items) => StateNoteTable.Note(items);

    /// <summary>
    /// The situation for the first message (docs/voice-llm-state-note.md "The State Note"): "Now: under fire.", from
    /// <see cref="SituationTable"/>'s fixed words alone, holding no number and no text from the game; null with none.
    /// </summary>
    public static string? Situation(Situation? situation) =>
        situation is { } known ? SituationTable.Start + SituationTable.Words[known] + "." : null;

    /// <summary>
    /// The names' line for the first message (docs/voice-llm.md "One Exchange", docs/crew-member-query.md "The Universe's Views"): each name of
    /// <c>ships</c>, <c>components</c> or <c>items</c> the player's words hold, at most four, with the views that hold
    /// it and its type, from the universe's database, holding no figure; null with none.
    /// </summary>
    public static string? Names(UniverseNames names, string words)
    {
        ArgumentNullException.ThrowIfNull(names);
        return names.Line(words);
    }
}

/// <summary>A tool's input the code refused, so that no query ran: the reason from a fixed set in the code.</summary>
internal sealed record ToolError(string Error);

/// <summary>A tool's result that is a fixed note of the code's own, holding no figure and no text from the game.</summary>
internal sealed record ToolNote(string Note);

/// <summary>
/// The source-generated JSON context of the allow-list's records, and of nothing else, so that a tool result can hold
/// only their fields. Names are written in snake case, and a field with no value is left out.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ToolError))]
[JsonSerializable(typeof(ToolNote))]
[JsonSerializable(typeof(RunDebriefFigures))]
[JsonSerializable(typeof(SessionDebriefFigures))]
internal sealed partial class LlmJson : JsonSerializerContext;
