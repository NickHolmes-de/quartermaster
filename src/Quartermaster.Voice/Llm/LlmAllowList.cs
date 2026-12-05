using System.Text.Json.Serialization;

namespace Quartermaster.Voice.Llm;

/// <summary>
/// The allow-list's records written in code (DATA-13, docs/voice.md "The Allow-List"): a debrief's figures, a refused
/// call's reason, and the state note and the situation of the first message. <see cref="LlmJson"/>, the
/// source-generated context that writes them, knows only these records, so that a field not in them has no way into a
/// request. A <c>query</c>'s result is the views' columns, written by <see cref="StoreQueryTool"/>. Every figure is a
/// string, rounded as it is to be spoken (<see cref="Figures"/>), and every name from the game is a
/// <see cref="GameName"/>, cleaned and cut at 64 characters. A field is added only by a commit that adds it here and to
/// the table in <c>docs/voice.md</c> together.
/// </summary>
public static class LlmAllowList
{
    /// <summary>
    /// The state note for the first message (docs/voice.md "The State Note"): built only from the fields' and bands'
    /// enums, its sentence from <see cref="StateNoteTable"/>'s fixed words, cut at 200 characters with ", and more.",
    /// holding no number and no text from the game; null with nothing out of its normal band.
    /// </summary>
    public static string? StateNote(IEnumerable<StateNoteItem> items) => StateNoteTable.Note(items);

    /// <summary>
    /// The situation for the first message (docs/voice.md "The State Note"): "Now: under fire.", from
    /// <see cref="SituationTable"/>'s fixed words alone, holding no number and no text from the game; null with none.
    /// </summary>
    public static string? Situation(Situation? situation) =>
        situation is { } known ? SituationTable.Start + SituationTable.Words[known] + "." : null;
}

/// <summary>One closed run, as a debrief gives it.</summary>
/// <param name="Date">The local date its work ended, without the time.</param>
public sealed record RunResult(
    string Activity,
    GameName? Ship,
    GameName? Faction,
    string Date,
    string Profit,
    string Hours,
    string? Rate,
    string RunningCosts);

/// <summary>
/// A run's debrief (docs/voice.md "What It Covers"): the run, and with four runs or more
/// of its activity its place by rate among the last ten, itself included, and their median rate.
/// </summary>
/// <param name="Place">The run's place as an ordinal: <c>3rd</c>.</param>
/// <param name="Of">How many runs it was compared with.</param>
public sealed record RunDebriefFigures(RunResult Run, string? Place, string? Of, string? MedianRate);

/// <summary>
/// A session's debrief: its length in the universe, its closed runs (up to five, the most profitable first), their
/// profit and the session's rate, its running costs paid, the legs it flew, and the runs still open and the entries
/// waiting for a label.
/// </summary>
public sealed record SessionDebriefFigures(
    string Hours,
    IReadOnlyList<RunResult> Runs,
    int? MoreRuns,
    string RunsClosed,
    string Profit,
    string? Rate,
    string RunningCosts,
    string Legs,
    string OpenRuns,
    string WaitingForLabel);

/// <summary>
/// A field of the state note (docs/voice.md "The State Note"): a vital, the hull or the shields, or a system's warning
/// light. The note is built from these and <see cref="StateNoteBand"/> alone, so that no text from the game can enter it.
/// </summary>
public enum StateNoteField
{
    Health,
    Oxygen,
    BodyTemperature,
    HeartRate,
    Hull,
    Shields,
    Food,
    Drink,
    PowerWarning,
    WeaponsWarning,
    ThrustersWarning,
    ShieldsWarning,
    CoolersWarning,
    QuantumDriveWarning,
    RadarWarning,
}

/// <summary>A band out of the normal one, as the state note names it: a vital's or the hull's, or a warning light's level.</summary>
public enum StateNoteBand
{
    Low,
    Cold,
    Hot,
    High,
    Minor,
    Major,
}

/// <summary>One item of the state note: a field out of its normal band.</summary>
public readonly record struct StateNoteItem(StateNoteField Field, StateNoteBand Band)
{
    /// <summary>Its words in the note, from the fixed table; null for a pairing the note never holds, such as health <c>major</c>.</summary>
    public string? Phrase => StateNoteTable.Phrases.GetValueOrDefault(this);
}

/// <summary>
/// The state note's fixed table and its order (docs/voice.md "The State Note"): each item's words, and the place of its
/// kind in the note, so that what the limit drops is what matters least.
/// </summary>
public static class StateNoteTable
{
    /// <summary>The longest note, the sentence's start and end included: about 50 tokens.</summary>
    public const int Longest = 200;

    /// <summary>How the note starts.</summary>
    public const string Start = "Not well now: ";

    /// <summary>How a note ends when items were dropped to fit <see cref="Longest"/>.</summary>
    public const string AndMore = ", and more.";

    /// <summary>Each warning light the note names, by its key as the stream names it; <c>prox</c>, <c>hit</c> and <c>misl</c> are left out.</summary>
    public static IReadOnlyDictionary<string, StateNoteField> Warnings { get; } = new Dictionary<string, StateNoteField>(StringComparer.Ordinal)
    {
        ["pwr"] = StateNoteField.PowerWarning,
        ["wpn"] = StateNoteField.WeaponsWarning,
        ["thr"] = StateNoteField.ThrustersWarning,
        ["shld"] = StateNoteField.ShieldsWarning,
        ["cool"] = StateNoteField.CoolersWarning,
        ["qdrv"] = StateNoteField.QuantumDriveWarning,
        ["radr"] = StateNoteField.RadarWarning,
    };

    /// <summary>Every item the note may hold, with its words.</summary>
    public static IReadOnlyDictionary<StateNoteItem, string> Phrases { get; } = BuildPhrases();

    /// <summary>
    /// The note for <paramref name="items"/>: "Not well now: heart rate high, shields warning (major).", its items in the
    /// note's order and cut to <see cref="Longest"/> with <see cref="AndMore"/>; null with no item, so that all well costs
    /// nothing. It holds no number.
    /// </summary>
    /// <exception cref="ArgumentException">An item is a pairing the note never holds.</exception>
    internal static string? Note(IEnumerable<StateNoteItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var phrases = items
            .Distinct()
            .OrderBy(Rank)
            .ThenBy(item => item.Field)
            .ThenBy(item => item.Band)
            .Select(item => item.Phrase ?? throw new ArgumentException($"The state note holds no {item.Field} {item.Band}", nameof(items)))
            .ToList();
        if (phrases.Count == 0)
        {
            return null;
        }

        var whole = Start + string.Join(", ", phrases) + ".";
        if (whole.Length <= Longest)
        {
            return whole;
        }

        // The first item that does not fit, and every one after it, is dropped, and the note says so.
        var text = Start + phrases[0];
        foreach (var phrase in phrases.Skip(1))
        {
            if (text.Length + 2 + phrase.Length + AndMore.Length > Longest)
            {
                break;
            }

            text += ", " + phrase;
        }

        return text + AndMore;
    }

    /// <summary>
    /// The place of an item's kind: the vitals but food and drink, then the hull and shields, then the major warnings,
    /// then food and drink, then the minor warnings, so that what bears on the next minutes comes first.
    /// </summary>
    private static int Rank(StateNoteItem item) => item.Field switch
    {
        StateNoteField.Health or StateNoteField.Oxygen or StateNoteField.BodyTemperature or StateNoteField.HeartRate => 0,
        StateNoteField.Hull or StateNoteField.Shields => 1,
        StateNoteField.Food or StateNoteField.Drink => 3,
        _ => item.Band == StateNoteBand.Major ? 2 : 4,
    };

    private static Dictionary<StateNoteItem, string> BuildPhrases()
    {
        var phrases = new Dictionary<StateNoteItem, string>
        {
            [new(StateNoteField.Health, StateNoteBand.Low)] = "health low",
            [new(StateNoteField.Oxygen, StateNoteBand.Low)] = "oxygen low",
            [new(StateNoteField.BodyTemperature, StateNoteBand.Cold)] = "body temperature cold",
            [new(StateNoteField.BodyTemperature, StateNoteBand.Hot)] = "body temperature hot",
            [new(StateNoteField.HeartRate, StateNoteBand.High)] = "heart rate high",
            [new(StateNoteField.Hull, StateNoteBand.Low)] = "hull low",
            [new(StateNoteField.Shields, StateNoteBand.Low)] = "shields low",
            [new(StateNoteField.Food, StateNoteBand.Low)] = "food low",
            [new(StateNoteField.Drink, StateNoteBand.Low)] = "drink low",
        };
        (StateNoteField Field, string System)[] systems =
        [
            (StateNoteField.PowerWarning, "power"),
            (StateNoteField.WeaponsWarning, "weapons"),
            (StateNoteField.ThrustersWarning, "thrusters"),
            (StateNoteField.ShieldsWarning, "shields"),
            (StateNoteField.CoolersWarning, "coolers"),
            (StateNoteField.QuantumDriveWarning, "quantum drive"),
            (StateNoteField.RadarWarning, "radar"),
        ];
        foreach (var (field, system) in systems)
        {
            phrases[new(field, StateNoteBand.Major)] = $"{system} warning (major)";
            phrases[new(field, StateNoteBand.Minor)] = $"{system} warning (minor)";
        }

        return phrases;
    }
}

/// <summary>
/// The moment the player is in, which sets how Mags speaks and never what it says (docs/voice.md "The State Note",
/// docs/crew-member.md "The Tone From the Situation"), in the order the first that holds is chosen.
/// </summary>
public enum Situation
{
    UnderFire,
    JustDied,
    FuelLow,
    JustPaid,
    InPort,
    InFlight,
    OnFoot,
}

/// <summary>The situation's fixed words, the only text of it that is sent.</summary>
public static class SituationTable
{
    /// <summary>How the situation's sentence starts.</summary>
    public const string Start = "Now: ";

    /// <summary>Each situation's words.</summary>
    public static IReadOnlyDictionary<Situation, string> Words { get; } = new Dictionary<Situation, string>
    {
        [Situation.UnderFire] = "under fire",
        [Situation.JustDied] = "just died",
        [Situation.FuelLow] = "fuel low",
        [Situation.JustPaid] = "just paid",
        [Situation.InPort] = "in port",
        [Situation.InFlight] = "in flight",
        [Situation.OnFoot] = "on foot",
    };
}

/// <summary>
/// The state now, as one read gives it as an exchange starts: the state note's items, and the situation, null with no
/// stream or no game running.
/// </summary>
public sealed record StateNow(IReadOnlyList<StateNoteItem> Items, Situation? Situation = null)
{
    /// <summary>Nothing out of its band, and no situation.</summary>
    public static StateNow None { get; } = new([]);
}

/// <summary>A tool's input the code refused, so that no query ran: the reason from a fixed set in the code.</summary>
internal sealed record ToolError(string Error);

/// <summary>
/// The source-generated JSON context of the allow-list's records, and of nothing else, so that a tool result can hold
/// only their fields. Names are written in snake case, and a field with no value is left out.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ToolError))]
[JsonSerializable(typeof(RunDebriefFigures))]
[JsonSerializable(typeof(SessionDebriefFigures))]
internal sealed partial class LlmJson : JsonSerializerContext;
