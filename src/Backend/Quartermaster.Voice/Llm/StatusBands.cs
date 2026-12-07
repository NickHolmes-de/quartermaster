namespace Quartermaster.Voice.Llm;

/// <summary>
/// The bands of the player's and the ship's state, as one table, each field's thresholds beside it, so that a threshold
/// is set in one place (docs/voice-llm-readings.md "The Bands"). A threshold comes from a recorded session, never a
/// guess: where the game warns on the HUD, the band starts at the reading at its first warning; where it doesn't, at
/// the edge of what calm play showed. The words and the notes are the ones the state note and <c>now</c>'s views share.
/// </summary>
public static class StatusBands
{
    public const string Normal = "normal";

    /// <summary>A field the app can't read: said as not known, never taken as well ("Unknown Is Not Well").</summary>
    public const string Unknown = "unknown";

    /// <summary>The whole result's note with no game, no stream, or no frame for 2 s.</summary>
    public const string NoStreamNote = "no stream";

    /// <summary>The health, oxygen, food and drink: low below the reading at the HUD's first warning, from #353's session, set in #356.</summary>
    public static FieldBands Health { get; } = new(LowWord: "low", LowBelow: null);

    /// <inheritdoc cref="Health"/>
    public static FieldBands Oxygen { get; } = new(LowWord: "low", LowBelow: null);

    /// <inheritdoc cref="Health"/>
    public static FieldBands Food { get; } = new(LowWord: "low", LowBelow: null);

    /// <inheritdoc cref="Health"/>
    public static FieldBands Drink { get; } = new(LowWord: "low", LowBelow: null);

    /// <summary>Cold and hot beyond the readings at the HUD's cold and hot warnings, in °C, from #353's session, set in #356.</summary>
    public static FieldBands BodyTemperature { get; } = new(LowWord: "cold", LowBelow: null, HighWord: "hot", HighAbove: null);

    /// <summary>High above 113 bpm, the most seen on LIVE (docs/telemetry-stream.md "What the Stream Holds"); checked against #353's calm play in #356.</summary>
    public static FieldBands HeartRate { get; } = new(HighWord: "high", HighAbove: 113);

    /// <summary>The hull and the shields, on 5.0: low below the reading at the HUD's first warning, from a 5.0 session, set in #357.</summary>
    public static FieldBands Hull { get; } = new(LowWord: "low", LowBelow: null);

    /// <inheritdoc cref="Hull"/>
    public static FieldBands Shields { get; } = new(LowWord: "low", LowBelow: null);

    /// <summary>A state of the ship's warning lights that is lit: <c>minor</c> or <c>major</c>.</summary>
    public static bool IsLit(string state) => state is "minor" or "major";

    /// <summary>
    /// Each warning light's word, by its key as the stream names it, so that the LLM hears the system and never the
    /// stream's key; the state note names the same systems (docs/voice-llm-readings.md "The Game's Readings as Views").
    /// </summary>
    public static IReadOnlyDictionary<string, string> WarningWords { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["pwr"] = "power",
        ["wpn"] = "weapons",
        ["thr"] = "thrusters",
        ["shld"] = "shields",
        ["cool"] = "coolers",
        ["qdrv"] = "quantum drive",
        ["radr"] = "radar",
        ["prox"] = "proximity",
        ["hit"] = "hit",
        ["misl"] = "missile",
    };
}
