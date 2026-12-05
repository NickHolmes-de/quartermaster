namespace Quartermaster.Voice.Llm;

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
