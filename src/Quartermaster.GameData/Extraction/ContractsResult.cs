namespace Quartermaster.GameData.Extraction;

/// <summary>The contracts, factions and standings, and what was left out, counted and never named (docs/universe-store.md "Contracts, Factions and Standings").</summary>
/// <param name="Factions">Each faction.</param>
/// <param name="Ladders">Each standing scope that is no placeholder.</param>
/// <param name="Standings">Each standing of those ladders.</param>
/// <param name="Contracts">Each released contract, in the database's order.</param>
/// <param name="Areas">Each place of each area.</param>
/// <param name="MissingRecords">The references, of a contract, its handler, a faction or a ladder, to a record the database lacks.</param>
/// <param name="UnreadableRecords">The generator, faction, scope, locality and legacy contracts' entry records left out since a field the extraction reads is gone or of another type, and the entries kept without the standings they can't give.</param>
/// <param name="UnknownPlaces">The places an area names that the places' table lacks.</param>
public sealed record ContractsResult(
    IReadOnlyList<ExtractedFaction> Factions,
    IReadOnlyList<ExtractedLadder> Ladders,
    IReadOnlyList<ExtractedStanding> Standings,
    IReadOnlyList<ExtractedContract> Contracts,
    IReadOnlyList<ExtractedArea> Areas,
    int MissingRecords,
    int UnreadableRecords,
    int UnknownPlaces);
