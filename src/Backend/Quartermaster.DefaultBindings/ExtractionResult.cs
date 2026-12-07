namespace Quartermaster.DefaultBindings;

/// <summary>
/// What one run of <see cref="Extraction.Run"/> wrote.
/// </summary>
/// <param name="ActionCount">The actions in the table.</param>
/// <param name="Build">The build they came from.</param>
/// <param name="HasLabels">Whether the archive held the English text, without which no action has a display name.</param>
internal sealed record ExtractionResult(int ActionCount, string Build, bool HasLabels);
