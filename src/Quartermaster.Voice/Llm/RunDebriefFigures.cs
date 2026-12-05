namespace Quartermaster.Voice.Llm;

/// <summary>
/// A run's debrief (docs/voice-debriefs.md "What It Covers"): the run, and with four runs or more
/// of its activity its place by rate among the last ten, itself included, and their median rate.
/// </summary>
/// <param name="Place">The run's place as an ordinal: <c>3rd</c>.</param>
/// <param name="Of">How many runs it was compared with.</param>
public sealed record RunDebriefFigures(RunResult Run, string? Place, string? Of, string? MedianRate);
