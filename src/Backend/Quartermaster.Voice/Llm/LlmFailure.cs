namespace Quartermaster.Voice.Llm;

/// <summary>How a request failed, each ending its exchange (docs/voice-llm-checking.md "The Limits").</summary>
public enum LlmFailure
{
    /// <summary>The API refused the key (401 or 403).</summary>
    KeyRefused,

    /// <summary>Any other status, or a stream that ended in an error.</summary>
    Failed,

    /// <summary>The request or its exchange ran out of time (CLOUD-4).</summary>
    TimedOut,

    /// <summary>The response was larger than the bound (CLOUD-9), or the request than the code sends.</summary>
    TooLarge,

    /// <summary>No connection could be made.</summary>
    Unreachable,
}
