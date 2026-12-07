namespace Quartermaster.Game.GameLog;

/// <summary>
/// How a contract ended, from <c>&lt;EndMission&gt;</c>'s <c>CompletionType</c> (ADR 0022 "Which lines become which
/// records"): <c>Complete</c>, <c>Fail</c> and <c>Abandon</c> each have a case, and any other word, such as
/// <c>Deactivate</c>, is <see cref="Ended"/>.
/// </summary>
public enum ContractEnd
{
    Completed,

    Failed,

    Abandoned,

    /// <summary>Ended for any other reason the game gives, <c>Deactivate</c> among them.</summary>
    Ended,
}
