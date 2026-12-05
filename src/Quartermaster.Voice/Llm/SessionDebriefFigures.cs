namespace Quartermaster.Voice.Llm;

/// <summary>
/// A session's debrief: its length in the universe, its closed runs (up to five, the most profitable first), their
/// profit and the session's rate, its running costs paid, the legs it flew, and the runs still open and the entries
/// waiting for a label.
/// </summary>
public sealed record SessionDebriefFigures(
    string Hours,
    IReadOnlyList<RunResult> Runs,
    int? MoreRuns,
    string RunsClosed,
    string Profit,
    string? Rate,
    string RunningCosts,
    string Legs,
    string OpenRuns,
    string WaitingForLabel);
