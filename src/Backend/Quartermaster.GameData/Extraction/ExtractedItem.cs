namespace Quartermaster.GameData.Extraction;

/// <summary>An item a player can hold, as the extraction reads it (docs/universe-store.md "Items and Components").</summary>
/// <param name="Record">The record's name without its struct, <c>POWR_AEGS_S02_Maelstrom_SCItem</c>.</param>
/// <param name="Name">Its display name, "Maelstrom".</param>
/// <param name="Type"><c>AttachDef.Type</c> as the game has it: <c>PowerPlant</c>, <c>Char_Armor_Helmet</c>.</param>
/// <param name="Size"><c>AttachDef.Size</c>.</param>
/// <param name="Grade"><c>A</c> to <c>D</c> from <c>AttachDef.Grade</c> 1 to 4; null for another or none.</param>
/// <param name="Class">The description's <c>Class:</c> line, one of <see cref="ItemsExtraction.Classes"/>; null for none.</param>
/// <param name="Manufacturer">Its maker's name.</param>
/// <param name="Component">A ship component's stats, for an item of <see cref="ItemsExtraction.ComponentTypes"/>; else null.</param>
public sealed record ExtractedItem(
    string Record,
    string Name,
    string? Type,
    int? Size,
    string? Grade,
    string? Class,
    string? Manufacturer,
    ExtractedComponent? Component);
