using System.Text.Json;

namespace Quartermaster.Voice.Llm;

internal sealed record TextBlock(string Text)
{
    /// <summary>Never the text, so that a block printed by mistake can't put it in the log (DATA-19).</summary>
    public override string ToString() => "TextBlock";
}

/// <param name="Input">The tool's input, as the LLM wrote it, checked by <see cref="LlmTools.Parse"/> before use.</param>
internal sealed record ToolUseBlock(string Id, string Name, JsonElement Input);

/// <param name="Content">
/// The result as UTF-8 JSON from <see cref="LlmJson"/>, the allow-list's context, as it was serialised and bounded,
/// so that it is written into the request with no turn through a string.
/// </param>
internal sealed record ToolResultBlock(string ToolUseId, ReadOnlyMemory<byte> Content, bool IsError);

/// <summary>
/// The LLM's thinking before a tool call, sent back unchanged with the tool's results, as the API asks when thinking is
/// on (<see cref="LlmThinking.AdaptiveLow"/>). Its text is empty unless a summary is asked for, which the app never does.
/// </summary>
internal sealed record ThinkingBlock(string Thinking, string Signature)
{
    /// <summary>Never the text, so that a block printed by mistake can't put it in the log (DATA-19).</summary>
    public override string ToString() => "ThinkingBlock";
}

/// <summary>Thinking the API returns encrypted, sent back unchanged as <see cref="ThinkingBlock"/> is.</summary>
internal sealed record RedactedThinkingBlock(string Data)
{
    public override string ToString() => "RedactedThinkingBlock";
}

/// <summary>
/// A block of a message: a case of its own for text, a tool's use and a tool's result, and the thinking sent back,
/// so that a new kind of block is a compile error until the client writes it.
/// </summary>
public union LlmBlock(TextBlock, ToolUseBlock, ToolResultBlock, ThinkingBlock, RedactedThinkingBlock);

/// <summary>How a request asks the model to think (docs/voice.md "The Models").</summary>
public enum LlmThinking
{
    /// <summary>Thinking off, as the app sends every request: <see cref="LlmModels.ThinkingOff"/>.</summary>
    Off,

    /// <summary>Adaptive thinking at <c>low</c> effort, which only <c>measure-llm</c> sends, to compare it with off.</summary>
    AdaptiveLow,
}

/// <summary>A message of the conversation, the player's (<c>user</c>) or the LLM's (<c>assistant</c>).</summary>
public sealed record LlmMessage(string Role, IReadOnlyList<LlmBlock> Content);

/// <summary>One request to the Messages API (ADR 0012).</summary>
/// <param name="ToolChoiceNone">Whether the LLM may call no tool, as the last request of an exchange is sent (CLOUD-5).</param>
/// <param name="Thinking">How the model is to think: off, as the app sends it, unless <c>measure-llm</c> asks otherwise.</param>
public sealed record LlmRequest(
    string Model,
    int MaxTokens,
    string System,
    IReadOnlyList<ToolDefinition> Tools,
    IReadOnlyList<LlmMessage> Messages,
    bool ToolChoiceNone,
    LlmThinking Thinking = LlmThinking.Off);

/// <summary>What one request returned: the LLM's blocks, why it stopped, and its token counts from <c>usage</c>.</summary>
/// <param name="InputTokens">The input read anew, past the cache: <c>input_tokens</c>.</param>
/// <param name="CacheReadTokens">The input served from the cache: <c>cache_read_input_tokens</c>.</param>
/// <param name="CacheWriteTokens">The input written to the cache: <c>cache_creation_input_tokens</c>.</param>
public sealed record LlmResponse(
    IReadOnlyList<LlmBlock> Content,
    string? StopReason,
    int InputTokens,
    int OutputTokens,
    int CacheReadTokens = 0,
    int CacheWriteTokens = 0);

/// <summary>How a request failed, each ending its exchange (docs/voice.md "The Limits").</summary>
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
