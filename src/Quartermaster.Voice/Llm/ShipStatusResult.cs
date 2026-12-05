namespace Quartermaster.Voice.Llm;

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
