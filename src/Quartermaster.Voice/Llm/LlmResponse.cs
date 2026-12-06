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
    int CacheWriteTokens = 0)
{
    /// <summary>
    /// The names of the tools the response called whose input passed <see cref="LlmTools.Parse"/>'s check, in order; a
    /// call it refused is left out.
    /// </summary>
    public IEnumerable<string> ToolsCalled =>
        Content.Select(b => b.Value).OfType<ToolUseBlock>()
            .Where(u => LlmTools.Parse(u.Id, u.Name, u.Input).Value is not RefusedCall)
            .Select(u => u.Name);

    /// <summary>
    /// The response's text blocks joined, as the LLM wrote them. A method, so that the record's <c>ToString</c> never
    /// prints the text (DATA-19).
    /// </summary>
    public string Text() => string.Concat(Content.Select(b => b.Value).OfType<TextBlock>().Select(b => b.Text));
}
