namespace Quartermaster.GameData.Extraction;

/// <summary>A mining provider tied to its place (docs/universe-store.md "Mining and Refining").</summary>
/// <param name="Provider">The provider's record's name without its struct, <c>HPP_Stanton1a</c>.</param>
/// <param name="Place">The place's key, its record's full name, <c>StarMapObject.Stanton1a</c>.</param>
public sealed record ExtractedProviderPlace(string Provider, string Place);
