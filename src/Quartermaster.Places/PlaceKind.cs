namespace Quartermaster.Places;

/// <summary>
/// A place's kind (docs/locations.md "What Is Kept").
/// </summary>
public enum PlaceKind
{
    /// <summary>Any type the table lacks a kind for.</summary>
    Place,
    System,
    Star,
    Planet,
    Moon,
    City,
    Station,
    Outpost,
    Asteroid,
    JumpPoint,
    PointOfInterest,
}
