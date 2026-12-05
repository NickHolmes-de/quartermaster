namespace Quartermaster.Voice.Llm;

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
