namespace Quartermaster.Places;

/// <summary>
/// The store of places for one channel, as its file holds it: a header that names the build it came from, then
/// the places (docs/locations.md "The Store").
/// </summary>
/// <param name="Format">The file's format, <see cref="CurrentFormat"/>.</param>
/// <param name="Channel">The channel it was built for, such as <c>LIVE</c>.</param>
/// <param name="Branch">The game's branch, such as <c>sc-alpha-4.10.0</c>.</param>
/// <param name="Version">The game's version, such as <c>4.10.201.48085</c>.</param>
/// <param name="Build">The build, <c>build_manifest.id</c>'s <c>RequestedP4ChangeNum</c>, which <c>Game.log</c> names.</param>
/// <param name="BuiltAt">When the store was built.</param>
/// <param name="Places">The places.</param>
public sealed record PlaceStore(
    int Format,
    string Channel,
    string Branch,
    string Version,
    string Build,
    DateTimeOffset BuiltAt,
    IReadOnlyList<Place> Places)
{
    /// <summary>
    /// The format this code writes and reads.
    /// </summary>
    public const int CurrentFormat = 2;
}
