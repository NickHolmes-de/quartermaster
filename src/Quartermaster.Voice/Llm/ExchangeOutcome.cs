namespace Quartermaster.Voice.Llm;

/// <summary>How an exchange ended, or why none started.</summary>
public enum ExchangeOutcome
{
    /// <summary>None started: the player had moved on before it could.</summary>
    NotStartedMovedOn,

    /// <summary>None started: no Anthropic key is set, or the keys can't be read.</summary>
    NotStartedNoKey,

    /// <summary>None started: the 30 seconds from the button's release had passed.</summary>
    NotStartedTimedOut,

    /// <summary>None started: the hourly bound is reached (CLOUD-7).</summary>
    NotStartedPaused,

    /// <summary>The answer was spoken whole, in <see cref="ExchangeEnding.Count"/> sentences.</summary>
    Answered,

    /// <summary>A sentence failed the number check, and the answer was cut there (CLOUD-10).</summary>
    AnswerCut,

    /// <summary>The answer held no sentence.</summary>
    NoText,

    /// <summary><see cref="ExchangeEnding.Count"/> actions the LLM chose were handed on to be carried out.</summary>
    ActionsHandedOn,

    /// <summary>The LLM chose actions, none of them among the game's.</summary>
    NoActionFound,

    /// <summary>The last request, sent with <c>tool_choice</c> <c>none</c>, still called a tool.</summary>
    NoAnswerAfterLastRequest,

    /// <summary>The player moved on during it.</summary>
    MovedOn,

    /// <summary>Its 30 seconds or a request's 15 passed.</summary>
    TimedOut,

    /// <summary>A request failed, as <see cref="ExchangeEnding.Failure"/> says.</summary>
    RequestFailed,

    /// <summary>Anything else threw, of the type <see cref="ExchangeEnding.Failure"/> names.</summary>
    Failed,
}
