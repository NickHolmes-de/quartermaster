namespace Quartermaster.GameData.Extraction;

/// <summary>
/// The ships the extraction keeps, and what it left out, counted and never named (docs/universe-store.md "Ships").
/// </summary>
/// <param name="Ships">Each kept ship record, in the database's order.</param>
/// <param name="NamesDisagreeing">The display names whose kept records differ on a figure.</param>
/// <param name="MissingRecords">The entries naming a record the database lacks, counted in each kept ship's flattened loadout.</param>
/// <param name="EncryptedLoadouts">The loadouts in an encrypted file, which the app never reads (ADR 0024), counted in each kept ship's flattened loadout.</param>
/// <param name="UnreadableRecords">The vehicle records left out since a field the extraction reads is gone or of another type.</param>
public sealed record ShipsResult(IReadOnlyList<ExtractedShip> Ships, int NamesDisagreeing, int MissingRecords, int EncryptedLoadouts, int UnreadableRecords);
