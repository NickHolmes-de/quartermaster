using System.Globalization;

namespace Mags.Game.Telemetry;

/// <summary>
/// The capture file <c>telemetry-watch --record</c> writes and <c>summarise-session</c> reads
/// (docs/telemetry-recording.md "Recording a Session"): a header with the time the watch started, then one tab-separated
/// line per change, <c>seconds, path, value</c>, with no value for a path that went missing. It keeps what the
/// ledger's design and the bands of the player's state need and no more: the enums, flags and parts of a frame,
/// the numbers in <see cref="NumericPaths"/> and the text in <see cref="TextPaths"/>.
/// </summary>
public static class Capture
{
    public const string Header = "# mags telemetry capture 1";

    /// <summary>The header a build before the app was renamed wrote, which is read as <see cref="Header"/>.</summary>
    public const string OldHeader = "# quartermaster telemetry capture 1";

    public const string StartedPrefix = "# started ";

    public const string Balance = "actor.state.uec_balance";

    public const string HydrogenFuel = "vehicle.state.flight.instruments.hydrogen_fuel";

    public const string QuantumFuel = "vehicle.state.flight.instruments.quantum_fuel";

    public const string Locomotion = "actor.state.locomotion";

    public const string ClassName = "vehicle.state.class_name";

    public const string QuantumState = "vehicle.state.quantum_travel.state";

    public const string Vehicle = "vehicle";

    public const string HealthCurrent = "actor.vitals.health.current";

    public const string HealthMax = "actor.vitals.health.max";

    public const string OxygenCurrent = "actor.vitals.oxygen.current";

    public const string OxygenMax = "actor.vitals.oxygen.max";

    public const string HungerCurrent = "actor.vitals.hunger.current";

    public const string HungerMax = "actor.vitals.hunger.max";

    public const string ThirstCurrent = "actor.vitals.thirst.current";

    public const string ThirstMax = "actor.vitals.thirst.max";

    public const string BodyTemperature = "actor.vitals.body_temperature.current";

    public const string HeartRate = "actor.vitals.heart_rate";

    public const string ExternalTemperature = "actor.environment.external_temperature";

    /// <summary>The hull's health, a share, on 5.0 only.</summary>
    public const string Hull = "vehicle.state.health";

    /// <summary>The shields' level, a share, on 5.0 only.</summary>
    public const string Shields = "vehicle.state.shields.level";

    /// <summary>
    /// The numbers of the character's vitals and surroundings, and the ship's hull and shields, that a capture
    /// keeps, so that <c>player_now</c>'s bands are set from a recorded session (docs/voice-llm-readings.md "The
    /// Bands").
    /// </summary>
    public static readonly IReadOnlyList<string> VitalPaths =
    [
        HealthCurrent, HealthMax, OxygenCurrent, OxygenMax, HungerCurrent, HungerMax, ThirstCurrent, ThirstMax,
        BodyTemperature, HeartRate, ExternalTemperature, Hull, Shields,
    ];

    /// <summary>The numbers a capture keeps: the balance, the ship's two fuels, and <see cref="VitalPaths"/>.</summary>
    public static readonly IReadOnlyList<string> NumericPaths = [Balance, HydrogenFuel, QuantumFuel, .. VitalPaths];

    /// <summary>The text a capture keeps: the ship's class, which is no personal data (its instance name is).</summary>
    public static readonly IReadOnlyList<string> TextPaths = [ClassName];

    /// <summary>Whether a capture keeps a change to this path.</summary>
    public static bool Keeps(string path, FieldKind kind) => kind switch
    {
        FieldKind.Enum or FieldKind.Bool => true,
        FieldKind.Message => !path.Contains('[', StringComparison.Ordinal),
        FieldKind.Number => NumericPaths.Contains(path),
        FieldKind.Text => TextPaths.Contains(path),
        _ => false,
    };

    /// <summary>One line of the capture, without the line end.</summary>
    public static string Line(TimeSpan elapsed, string path, string? value)
    {
        ArgumentNullException.ThrowIfNull(path);
        Span<char> time = stackalloc char[32];
        if (!elapsed.TotalSeconds.TryFormat(time, out var timeLength, "0.000", CultureInfo.InvariantCulture))
        {
            // Only a time of more digits than any session has.
            return Line(elapsed.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture), path, value);
        }

        return Line(time[..timeLength], path, value);
    }

    /// <summary>The line put together in one buffer, the value cleaned of tabs and line ends as it is copied.</summary>
    private static string Line(ReadOnlySpan<char> time, string path, string? value)
    {
        var length = time.Length + 1 + path.Length + (value is null ? 0 : 1 + value.Length);
        Span<char> line = length <= 256 ? stackalloc char[length] : new char[length];
        time.CopyTo(line);
        var at = time.Length;
        line[at++] = '\t';
        path.CopyTo(line[at..]);
        at += path.Length;
        if (value is not null)
        {
            line[at++] = '\t';
            foreach (var character in value)
            {
                line[at++] = character is '\t' or '\n' or '\r' ? ' ' : character;
            }
        }

        return new string(line);
    }
}
