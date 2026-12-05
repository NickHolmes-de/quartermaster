namespace Quartermaster.Voice.Llm;

/// <summary>
/// The hydrogen at this burn, as <c>ship_now</c>'s <c>hydrogen_lasts</c> is written from it (docs/voice.md "The Game's
/// Readings as Views"): the ship the player sits in, the hydrogen in the tank as a share, and how long it lasts at the
/// current burn, rounded as it is to be spoken (<see cref="Figures.Duration"/>). Or a note: "no ship seated", "not
/// flying as pilot", "landed" or "no reading at this burn".
/// </summary>
public sealed record EnduranceResult(GameName? Ship, string? InTank, string? Lasts, string? Note);

/// <summary>
/// One field of the player's or the ship's state: its figure, rounded as it is to be spoken, and its band
/// (docs/voice.md "The Bands"). A field the layer holds no value for has the band <c>unknown</c> and no figure; one
/// whose thresholds are not yet set has its figure and no band; one that is a state, such as <c>breathable</c>, has its
/// band and no figure.
/// </summary>
public sealed record StatusField(string? Figure, string? Band)
{
    /// <summary>A field the app can't read, said as not known, never as well.</summary>
    public static StatusField Unknown { get; } = new(null, StatusBands.Unknown);

    /// <summary>The field for <paramref name="value"/>: its figure and its band, or <see cref="Unknown"/> with no value.</summary>
    public static StatusField Of(double? value, Func<double, string> figure, FieldBands? bands = null) =>
        value is { } read ? new(figure(read), bands?.Of(read)) : Unknown;

    /// <summary>A state as its band, with no figure: <c>yes</c> or <c>no</c>, or <see cref="Unknown"/> with none.</summary>
    public static StatusField State(string? state) => state is null ? Unknown : new(null, state);
}

/// <summary>
/// The player's character now, each field with its figure and its band, as <c>player_now</c>'s bands are written from
/// it. Or the note "no stream", with no field.
/// </summary>
/// <param name="Food">The game's <c>hunger</c>, a share of how fed the character is.</param>
/// <param name="Drink">The game's <c>thirst</c>, a share of how watered the character is.</param>
/// <param name="Breathable"><c>yes</c> or <c>no</c>: the air where the player is.</param>
/// <param name="CrimeStat">The crime stat's level, on 5.0; <c>unknown</c> on a build with none.</param>
public sealed record PlayerStatusResult(
    StatusField? Health = null,
    StatusField? Oxygen = null,
    StatusField? Food = null,
    StatusField? Drink = null,
    StatusField? BodyTemperature = null,
    StatusField? HeartRate = null,
    StatusField? Breathable = null,
    StatusField? OutsideTemperature = null,
    StatusField? CrimeStat = null,
    string? Note = null);

/// <summary>A warning light that is lit: its system's word, from <see cref="StatusBands.WarningWords"/>, and its level.</summary>
/// <param name="Light">The system's word, such as <c>shields</c>.</param>
/// <param name="Level"><c>minor</c> or <c>major</c>.</param>
public sealed record ShipWarning(string Light, string Level);

/// <summary>
/// The ship the player sits in, and each field with its state or its figure, as <c>ship_now</c>'s states and bands and
/// <c>warnings_now</c> are written from it. Or the note "no stream" or "no ship seated", with no field.
/// </summary>
/// <param name="Power">The power plant: <c>on</c> or <c>off</c>.</param>
/// <param name="ShieldPower">The shields' power: <c>on</c> or <c>off</c>.</param>
/// <param name="Gear"><c>down</c>, <c>up</c> or <c>moving</c>.</param>
/// <param name="Vtol"><c>on</c>, <c>off</c> or <c>moving</c>.</param>
/// <param name="Landed"><c>yes</c> or <c>no</c>.</param>
/// <param name="Warnings">Only the lights lit, in the stream's order; empty with none.</param>
/// <param name="Count">How many lights are lit; <c>unknown</c> when a light's state is not known, so that an empty list is never said as all clear when it was not read.</param>
/// <param name="Hull">The hull, on 5.0; <c>unknown</c> on a build with none.</param>
/// <param name="Shields">The shields' level, on 5.0; <c>unknown</c> on a build with none.</param>
public sealed record ShipStatusResult(
    GameName? Ship = null,
    StatusField? Power = null,
    StatusField? ShieldPower = null,
    StatusField? Gear = null,
    StatusField? Vtol = null,
    StatusField? Landed = null,
    IReadOnlyList<ShipWarning>? Warnings = null,
    string? Count = null,
    StatusField? Hydrogen = null,
    StatusField? Quantum = null,
    StatusField? Decoys = null,
    StatusField? Noise = null,
    StatusField? Hull = null,
    StatusField? Shields = null,
    string? Note = null);
