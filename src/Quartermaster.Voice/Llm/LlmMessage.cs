namespace Quartermaster.Voice.Llm;

/// <summary>A message of the conversation, the player's (<c>user</c>) or the LLM's (<c>assistant</c>).</summary>
public sealed record LlmMessage(string Role, IReadOnlyList<LlmBlock> Content);
