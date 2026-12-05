namespace Quartermaster.GameData.Extraction;

/// <summary>What <see cref="GameDataExtraction.Run"/> builds from a channel's archive: its places, its ships and its items.</summary>
public sealed record GameDataResult(PlacesResult Places, ShipsResult Ships, ItemsResult Items);
