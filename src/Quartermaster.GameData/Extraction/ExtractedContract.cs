namespace Quartermaster.GameData.Extraction;

/// <summary>A released contract (docs/universe-store.md "Contracts, Factions and Standings").</summary>
/// <param name="Id">Its GUID, the exact key, in lower case with hyphens.</param>
/// <param name="Name">Its <c>debugName</c>, which <c>Game.log</c>'s marker names.</param>
/// <param name="Title">The text of its <c>Title</c>, any <c>~mission(…)</c> token left out; null where it has none.</param>
/// <param name="Kind">Its template's record's name without its struct, <c>Bounty</c>; null where it names none.</param>
/// <param name="Faction">Its handler's faction, the record's name without its struct; null where the handler names none.</param>
/// <param name="Ladder">Its handler's standing scope, the record's name without its struct; null where it names none.</param>
/// <param name="MinStanding">The least standing it is offered at; null with no range.</param>
/// <param name="MaxStanding">The greatest standing it is offered at; null with no range.</param>
/// <param name="GivesReputation">The fixed reputation it gives, below 0 where it takes reputation away, 0 where it gives none, null where it is calculated or not known.</param>
/// <param name="Areas">The areas it is offered in, each an area's key, as <see cref="ExtractedArea.Area"/> names it.</param>
/// <param name="Pools">The blueprint pools it gives.</param>
public sealed record ExtractedContract(
    string Id,
    string Name,
    string? Title,
    string? Kind,
    string? Faction,
    string? Ladder,
    string? MinStanding,
    string? MaxStanding,
    long? GivesReputation,
    IReadOnlyList<string> Areas,
    IReadOnlyList<ExtractedContractPool> Pools);
