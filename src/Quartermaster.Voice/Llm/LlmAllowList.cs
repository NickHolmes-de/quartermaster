using System.Text.Json.Serialization;

namespace Quartermaster.Voice.Llm;

/// <summary>
/// The allow-list (DATA-13, docs/voice.md "The Allow-List"): the records every tool result sent to the LLM is built
/// from, in one place. <see cref="LlmJson"/>, the source-generated context that writes them, knows only these records,
/// so that a field not in them has no way into a request. Every figure is a string, rounded as it is to be spoken
/// (<see cref="Figures"/>), and every name from the game is cleaned and cut at 64 characters. A field is added only by
/// a commit that adds it here and to the table in <c>docs/voice.md</c> together.
/// </summary>
public static class LlmAllowList
{
    /// <summary>The most rows a result holds; the rest are counted (docs/voice.md "The Ledger's Queries as Tools").</summary>
    public const int MostRows = 20;

    /// <summary>The largest result, as JSON, in bytes.</summary>
    public const int LargestResult = 8 * 1024;
}

/// <summary>The median and quartiles of a group's rates, in aUEC per hour.</summary>
public sealed record SpreadResult(string Median, string LowerQuartile, string UpperQuartile);

/// <summary>
/// One group of <c>earnings</c>: an activity, a ship or a faction, with its closed runs, profit, hours and pooled rate,
/// and the spread with four runs or more, or each run's rate with fewer.
/// </summary>
public sealed record EarningsGroup(
    string? Activity,
    string? Ship,
    string? Faction,
    string Runs,
    string Profit,
    string Hours,
    string? Rate,
    SpreadResult? Spread,
    IReadOnlyList<string>? RunRates);

/// <summary>What <c>earnings</c> returns: the period's groups, largest profit first, and the total of all its runs.</summary>
/// <param name="Period">The period asked for, as the tool takes it, and the month it stands for.</param>
/// <param name="MoreGroups">How many groups are left out past the most rows; null with none.</param>
/// <param name="Note">A note from a fixed set in the code, such as "no run in this period".</param>
public sealed record EarningsResult(
    string Period,
    string By,
    IReadOnlyList<EarningsGroup> Groups,
    int? MoreGroups,
    string TotalRuns,
    string TotalProfit,
    string TotalHours,
    string? TotalRate,
    string? Note);

/// <summary>One closed run, as <c>recent_runs</c> and a run's debrief give it.</summary>
/// <param name="Date">The local date its work ended, without the time.</param>
public sealed record RunResult(
    string Activity,
    string? Ship,
    string? Faction,
    string Date,
    string Profit,
    string Hours,
    string? Rate,
    string RunningCosts);

/// <summary>What <c>recent_runs</c> returns: the latest closed runs, newest first.</summary>
public sealed record RecentRunsResult(IReadOnlyList<RunResult> Runs, string? Note);

/// <summary>A ship's running costs of one kind: fuel, ammunition, repair or unknown.</summary>
public sealed record KindCostResult(string Kind, string Amount);

/// <summary>One ship's running costs over the period.</summary>
public sealed record ShipCostResult(
    string Ship,
    IReadOnlyList<KindCostResult> ByKind,
    string Total,
    string HoursFlown,
    string? PerHourFlown,
    string AgainstRuns,
    string OutsideRuns);

/// <summary>What <c>running_costs</c> returns: each ship's costs, the largest first.</summary>
public sealed record RunningCostsResult(string Period, IReadOnlyList<ShipCostResult> Ships, int? MoreShips, string? Note);

/// <summary>A run still open: its activity, its costs so far and its age in days.</summary>
public sealed record OpenRunResult(string Activity, string CostsSoFar, string AgeDays);

/// <summary>What <c>ledger_status</c> returns.</summary>
public sealed record LedgerStatusResult(
    IReadOnlyList<OpenRunResult> OpenRuns,
    int? MoreOpenRuns,
    string SpendingApart,
    string IncomeApart,
    string WaitingForLabel);

/// <summary>
/// A run's debrief (docs/voice.md "What It Covers"): the run as <c>recent_runs</c> gives it, and with four runs or more
/// of its activity its place by rate among the last ten, itself included, and their median rate.
/// </summary>
/// <param name="Place">The run's place as an ordinal: <c>3rd</c>.</param>
/// <param name="Of">How many runs it was compared with.</param>
public sealed record RunDebriefFigures(RunResult Run, string? Place, string? Of, string? MedianRate);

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

/// <summary>A tool's input the code refused, so that no query ran: the reason from a fixed set in the code.</summary>
public sealed record ToolError(string Error);

/// <summary>
/// The source-generated JSON context of the allow-list's records, and of nothing else, so that a tool result can hold
/// only their fields. Names are written in snake case, and a field with no value is left out.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(EarningsResult))]
[JsonSerializable(typeof(RecentRunsResult))]
[JsonSerializable(typeof(RunningCostsResult))]
[JsonSerializable(typeof(LedgerStatusResult))]
[JsonSerializable(typeof(ToolError))]
[JsonSerializable(typeof(RunDebriefFigures))]
[JsonSerializable(typeof(SessionDebriefFigures))]
public sealed partial class LlmJson : JsonSerializerContext;
