namespace Quartermaster.Voice.Llm;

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
