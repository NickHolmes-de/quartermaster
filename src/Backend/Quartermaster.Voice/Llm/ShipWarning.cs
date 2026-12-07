namespace Quartermaster.Voice.Llm;

/// <summary>A warning light that is lit: its system's word, from <see cref="StatusBands.WarningWords"/>, and its level.</summary>
/// <param name="Light">The system's word, such as <c>shields</c>.</param>
/// <param name="Level"><c>minor</c> or <c>major</c>.</param>
public sealed record ShipWarning(string Light, string Level);
