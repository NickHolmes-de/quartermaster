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
