using Quartermaster.Places;

namespace Quartermaster.GameData.Extraction;

/// <summary>
/// What an extraction built: the store, the containers it opened, and the game's types and amenities the tables
/// lack, so that a patch that adds one shows.
/// </summary>
public sealed record PlacesResult(PlaceStore Store, int ContainersOpened, IReadOnlyList<string> UnknownKinds, IReadOnlyList<string> UnknownServices);
