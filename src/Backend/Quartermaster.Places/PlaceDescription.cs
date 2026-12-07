namespace Quartermaster.Places;

/// <summary>
/// What a place is: its kind, what it is on or at (its parent, unless that is its system), its system, and the
/// services it offers by the table's keys.
/// </summary>
public sealed record PlaceDescription(Place Place, Place? On, Place? System, IReadOnlyList<string> Services);
