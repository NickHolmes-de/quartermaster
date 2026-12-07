namespace Quartermaster.Voice.Llm;

/// <summary>
/// The hydrogen at this burn, as <c>ship_now</c>'s <c>hydrogen_lasts</c> is written from it (docs/voice-llm-readings.md
/// "The Game's Readings as Views"): the ship the player sits in, the hydrogen in the tank as a share, and how long it lasts at the
/// current burn, rounded as it is to be spoken (<see cref="Figures.Duration"/>). Or a note: "no ship seated", "not
/// flying as pilot", "landed" or "no reading at this burn".
/// </summary>
public sealed record EnduranceResult(GameName? Ship, string? InTank, string? Lasts, string? Note);
