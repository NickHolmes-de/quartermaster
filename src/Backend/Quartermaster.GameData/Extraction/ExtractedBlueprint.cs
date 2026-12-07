namespace Quartermaster.GameData.Extraction;

/// <summary>A blueprint that names the item it makes (docs/universe-store.md "Blueprints").</summary>
/// <param name="Record">Its record's name without its struct, <c>BP_CRAFT_POWR_JUST_S00_Jennet_SCItem</c>.</param>
/// <param name="Item">The item it makes, its record's name without its struct.</param>
/// <param name="CraftMinutes">Its first tier's craft time in minutes; null where it has no recipe.</param>
/// <param name="Default">Whether every player has it (<c>defaultBlueprintSelection</c>).</param>
/// <param name="Parts">Each material of its first tier, the tree of costs flattened.</param>
public sealed record ExtractedBlueprint(string Record, string Item, double? CraftMinutes, bool Default, IReadOnlyList<ExtractedRecipePart> Parts);
