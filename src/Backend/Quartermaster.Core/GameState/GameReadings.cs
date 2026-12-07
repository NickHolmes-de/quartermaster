namespace Quartermaster.GameState;

/// <summary>
/// The readings, written by hand beside <see cref="GameSignals"/>. The fields
/// telemetry takes them from are in <c>TelemetryReadings.Table</c>.
/// </summary>
public static class GameReadings
{
    /// <summary>A share from 0 to 1, as a fraction.</summary>
    public const string Fraction = "fraction";

    public const string MetresPerSecond = "m/s";

    public const string Metres = "m";

    public const string BeatsPerMinute = "bpm";

    public const string Count = "count";

    /// <summary>Degrees Celsius.</summary>
    public const string Celsius = "°C";

    /// <summary>A level on a scale of the game's own, such as the crime stat.</summary>
    public const string Level = "level";

    /// <summary>The player's money, in aUEC.</summary>
    public const string Auec = "aUEC";

    public const string HydrogenFuel = "hydrogen_fuel";

    public const string QuantumFuel = "quantum_fuel";

    public const string Balance = "balance";

    public const string BoostReserves = "boost_reserves";

    public const string Speed = "speed";

    public const string RadarAltitude = "radar_altitude";

    public const string Health = "health";

    public const string Oxygen = "oxygen";

    public const string Hunger = "hunger";

    public const string Thirst = "thirst";

    public const string HeartRate = "heart_rate";

    public const string Decoys = "decoys";

    public const string Noise = "noise";

    public const string Hull = "hull";

    public const string Shields = "shields";

    /// <summary>The character's body temperature in °C, not a share of a gauge.</summary>
    public const string BodyTemperature = "body_temperature";

    /// <summary>The temperature outside the character, in °C.</summary>
    public const string ExternalTemperature = "external_temperature";

    /// <summary>The character's crime stat, on 5.0 only.</summary>
    public const string CrimeStat = "crime_stat";

    public static IReadOnlyList<Reading> All { get; } =
    [
        new(HydrogenFuel, Fraction, 0.01),
        new(QuantumFuel, Fraction, 0.01),
        new(Balance, Auec, 1, everyChange: true),
        new(BoostReserves, Fraction, 0.01),
        new(Speed, MetresPerSecond, 1),
        new(RadarAltitude, Metres, 1),
        new(Health, Fraction, 0.01),
        new(Oxygen, Fraction, 0.01),
        new(Hunger, Fraction, 0.01),
        new(Thirst, Fraction, 0.01),
        new(HeartRate, BeatsPerMinute, 1),
        new(Decoys, Count, 1),
        new(Noise, Count, 1),
        new(Hull, Fraction, 0.01),
        new(Shields, Fraction, 0.01),
        new(BodyTemperature, Celsius, 0.1),
        new(ExternalTemperature, Celsius, 1),
        new(CrimeStat, Level, 1),
    ];
}
