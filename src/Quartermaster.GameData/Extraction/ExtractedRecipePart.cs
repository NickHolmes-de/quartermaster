namespace Quartermaster.GameData.Extraction;

/// <summary>One material of a recipe: a resource or an item, in its slot (docs/universe-store.md "Blueprints").</summary>
/// <param name="Slot">The slot's display name, "Shell"; null where it has none.</param>
/// <param name="Resource">The refined resource, its record's name without its struct; null for an item.</param>
/// <param name="Item">The item it takes, its record's name without its struct; null for a resource.</param>
/// <param name="AmountScu">A resource's amount in SCU.</param>
/// <param name="ItemCount">An item's quantity.</param>
/// <param name="LeastQuality">Its <c>minQuality</c>, 0 to 1,000.</param>
/// <param name="PickCount">How many of the choice that holds it are taken; null where every one is.</param>
public sealed record ExtractedRecipePart(string? Slot, string? Resource, string? Item, double? AmountScu, int? ItemCount, int LeastQuality, int? PickCount);
