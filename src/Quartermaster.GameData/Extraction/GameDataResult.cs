namespace Quartermaster.GameData.Extraction;

/// <summary>What <see cref="GameDataExtraction.Run"/> builds from a channel's archive: its places, ships, items, blueprints and contracts.</summary>
public sealed record GameDataResult(PlacesResult Places, ShipsResult Ships, ItemsResult Items, BlueprintsResult Blueprints, ContractsResult Contracts);
