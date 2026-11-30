namespace Quartermaster.Places;

/// <summary>
/// One place in the store: a starmap record the extraction kept (docs/locations.md "What Is Kept").
/// </summary>
/// <param name="Key">Its record's name, such as <c>StarMapObject.RR_MIC_LEO</c>, unique in the store.</param>
/// <param name="Name">Its English name, such as <c>Port Tressler</c>.</param>
/// <param name="Kind">Its kind, from the game's type.</param>
/// <param name="Parent">Its parent's key, or null for a root, such as a star.</param>
/// <param name="Shown">Whether the starmap shows it.</param>
/// <param name="Position">Its position in metres within its system, or null when the containers give none.</param>
/// <param name="Services">Its services, by their keys in <see cref="Services"/>, or by the game's name for an amenity the table lacks.</param>
/// <param name="EntityNames">The entity names that stand for it in the game's logs, such as <c>OOC_Stanton_1b_Aberdeen</c>.</param>
/// <param name="Description">
/// Its own description from the starmap, cleaned and capped at 300 characters, or null when it has none or shares its
/// text with 2 places or more (docs/locations.md "What Is Kept").
/// </param>
public sealed record Place(
    string Key,
    string Name,
    PlaceKind Kind,
    string? Parent,
    bool Shown,
    Position? Position,
    IReadOnlyList<string> Services,
    IReadOnlyList<string> EntityNames,
    string? Description = null);

/// <summary>
/// A position in metres within a system.
/// </summary>
public readonly record struct Position(double X, double Y, double Z)
{
    /// <summary>
    /// The straight-line distance to <paramref name="other"/>, in metres.
    /// </summary>
    public double DistanceTo(Position other)
    {
        var (x, y, z) = (X - other.X, Y - other.Y, Z - other.Z);
        return Math.Sqrt((x * x) + (y * y) + (z * z));
    }
}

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
