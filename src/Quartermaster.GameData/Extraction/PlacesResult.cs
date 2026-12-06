using Quartermaster.Places;

namespace Quartermaster.GameData.Extraction;

/// <summary>
/// What an extraction built: the store, the containers it opened, and the game's types and amenities the tables
/// lack, so that a patch that adds one shows, and the starmap record each mining provider the containers name is tied to.
/// </summary>
/// <param name="Providers">The starmap record's GUID each mining provider is tied to, by the provider's GUID (<see cref="ObjectContainers.Providers"/>).</param>
public sealed record PlacesResult(PlaceStore Store, int ContainersOpened, IReadOnlyList<string> UnknownKinds, IReadOnlyList<string> UnknownServices, IReadOnlyDictionary<Guid, Guid> Providers);
