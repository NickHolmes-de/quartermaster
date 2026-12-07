namespace Quartermaster.Voice.Llm;

/// <summary>What every call has: the id of the LLM's tool use, and the tool's name.</summary>
public abstract record CheckedCall(string Id, string Name);
