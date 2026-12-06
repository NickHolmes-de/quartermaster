namespace Quartermaster.GameData.Extraction;

/// <summary>A place of an area a contract is offered in.</summary>
/// <param name="Area">The area's key: a <c>MissionLocality</c>'s record name, or a place's own where a contract names one place.</param>
/// <param name="Place">The place's key, <c>places.record</c>.</param>
public sealed record ExtractedArea(string Area, string Place);
