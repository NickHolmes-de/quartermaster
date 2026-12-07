namespace Quartermaster.Voice.Llm;

/// <summary>A request failed; the message names the kind and the HTTP status at most, never what was sent or returned.</summary>
internal sealed class LlmException : Exception
{
    public LlmException()
    {
    }

    public LlmException(string message)
        : base(message)
    {
    }

    public LlmException(string message, Exception inner)
        : base(message, inner)
    {
    }

    public LlmException(LlmFailure failure, int? status = null)
        : base(status is { } code ? $"{failure} ({code})" : failure.ToString())
    {
        Failure = failure;
        Status = status;
    }

    public LlmFailure Failure { get; }

    public int? Status { get; }
}

/// <summary>
/// The LLM behind an interface, so that a test answers with made-up responses and no test calls the service (ADR
/// 0012, T24).
/// </summary>
public interface ILlmClient
{
    /// <summary>
    /// Sends one request with the key, once, with no retry (CLOUD-3), handing each piece of text to
    /// <paramref name="text"/> as it streams in.
    /// </summary>
    /// <exception cref="LlmException">The request failed; the exchange ends.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    Task<LlmResponse> SendAsync(LlmRequest request, string key, Action<string>? text, CancellationToken cancellation);
}
