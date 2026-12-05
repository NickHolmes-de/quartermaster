namespace Quartermaster.Places;

/// <summary>
/// The store of places for one channel: the build it came from, then the places (docs/locations.md "The Store"). The
/// extraction fills it, and the universe's file's header is written from it and read back into it
/// (docs/universe-store.md "The Places in It").
/// </summary>
/// <param name="Channel">The channel it was built for, such as <c>LIVE</c>.</param>
/// <param name="Branch">The game's branch, such as <c>sc-alpha-4.10.0</c>.</param>
/// <param name="Version">The game's version, such as <c>4.10.201.48085</c>.</param>
/// <param name="Build">The build, <c>build_manifest.id</c>'s <c>RequestedP4ChangeNum</c>, which <c>Game.log</c> names.</param>
/// <param name="BuiltAt">When the store was built.</param>
/// <param name="Places">The places.</param>
public sealed record PlaceStore(
    string Channel,
    string Branch,
    string Version,
    string Build,
    DateTimeOffset BuiltAt,
    IReadOnlyList<Place> Places);
