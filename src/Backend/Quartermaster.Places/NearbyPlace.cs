namespace Quartermaster.Places;

/// <summary>
/// A place as seen from another: what it is, and how far it is (docs/locations.md "Distances").
/// </summary>
public sealed record NearbyPlace(PlaceDescription Description, Proximity Proximity);
