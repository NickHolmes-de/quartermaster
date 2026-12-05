using System.Globalization;

namespace Quartermaster.Voice.Llm;

/// <summary>
/// How an exchange ended (docs/voice-llm.md "One Exchange"), which <c>Answers.AskAsync</c> returns, so that the app's
/// log and <c>voice measure-llm</c> take it from one place. It holds no word of the player's, the answer or a tool's
/// result (DATA-19).
/// </summary>
/// <param name="Requests">The requests the exchange sent, at most <see cref="Answers.MostRequests"/>.</param>
/// <param name="Count">The sentences answered, or the actions handed on.</param>
/// <param name="Failure">A failed request's kind, or the type of what threw.</param>
/// <param name="CutAt">
/// For an answer the number check cut, the kind of the figure that failed, never the figure, so that how often the
/// check cuts, and on what, shows in the log (#332).
/// </param>
public sealed record ExchangeEnding(ExchangeOutcome Outcome, int Requests = 0, int Count = 0, string? Failure = null, FigureKind? CutAt = null)
{
    /// <summary>Whether an exchange started, and so counted against the hourly bound.</summary>
    public bool Started => Outcome is not (ExchangeOutcome.NotStartedMovedOn or ExchangeOutcome.NotStartedNoKey or ExchangeOutcome.NotStartedTimedOut or ExchangeOutcome.NotStartedPaused);

    /// <summary>The app's log line for it.</summary>
    public string Text => Outcome switch
    {
        ExchangeOutcome.NotStartedMovedOn => "No exchange was started, since the player had moved on",
        ExchangeOutcome.NotStartedNoKey => "No exchange was started, since no Anthropic key is set",
        ExchangeOutcome.NotStartedTimedOut => "No exchange was started, since its 30 seconds had passed",
        ExchangeOutcome.NotStartedPaused => "No exchange was started, since the hourly bound is reached",
        _ => $"The exchange ended: {How}",
    };

    private string How => Outcome switch
    {
        ExchangeOutcome.Answered => string.Create(CultureInfo.InvariantCulture, $"answered in {Count} sentences"),
        ExchangeOutcome.AnswerCut => CutAt is { } kind ? $"an answer cut by the number check, at {kind.Text()}" : "an answer cut by the number check",
        ExchangeOutcome.NoText => "no text in the answer",
        ExchangeOutcome.ActionsHandedOn => string.Create(CultureInfo.InvariantCulture, $"{Count} actions handed on to be carried out"),
        ExchangeOutcome.NoActionFound => "no action found among the game's",
        ExchangeOutcome.NoAnswerAfterLastRequest => "no answer after the last request",
        ExchangeOutcome.MovedOn => "the player moved on",
        ExchangeOutcome.TimedOut => "timed out",
        ExchangeOutcome.RequestFailed => $"a request failed, {Failure}",
        _ => Failure is null ? "it failed" : $"it failed: {Failure}",
    };
}
