namespace Quartermaster.GameData.Extraction;

/// <summary>What <see cref="GameDataExtraction.Run"/> builds from a channel's archive: its places and its ships.</summary>
public sealed record GameDataResult(PlacesResult Places, ShipsResult Ships);
