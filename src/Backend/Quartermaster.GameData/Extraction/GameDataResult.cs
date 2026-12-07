namespace Quartermaster.GameData.Extraction;

/// <summary>What <see cref="GameDataExtraction.Run"/> builds from a channel's archive: its places, ships, items, blueprints, contracts and mining.</summary>
public sealed record GameDataResult(PlacesResult Places, ShipsResult Ships, ItemsResult Items, BlueprintsResult Blueprints, ContractsResult Contracts, MiningResult Mining);
