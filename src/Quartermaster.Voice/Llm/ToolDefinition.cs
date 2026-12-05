namespace Quartermaster.Voice.Llm;

/// <summary>A tool as the request names it: its name, what it is for, and its input's schema as JSON.</summary>
public sealed record ToolDefinition(string Name, string Description, string InputSchema);
