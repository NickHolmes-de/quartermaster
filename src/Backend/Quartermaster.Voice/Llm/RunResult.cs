namespace Quartermaster.Voice.Llm;

/// <summary>One closed run, as a debrief gives it.</summary>
/// <param name="Date">The local date its work ended, without the time.</param>
public sealed record RunResult(
    string Activity,
    GameName? Ship,
    GameName? Faction,
    string Date,
    string Profit,
    string Hours,
    string? Rate,
    string RunningCosts);
