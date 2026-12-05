namespace Quartermaster.GameData.Extraction;

/// <summary>The items the extraction keeps, and what it left out, counted and never named (docs/universe-store.md "Items and Components").</summary>
/// <param name="Items">Each kept item, in the database's order.</param>
/// <param name="UnreadableRecords">The item and blueprint records left out since a field the extraction reads is gone or of another type.</param>
public sealed record ItemsResult(IReadOnlyList<ExtractedItem> Items, int UnreadableRecords);
