namespace Quartermaster.Voice.Speaking;

/// <summary>A prerecorded clip: the name the code and the log know it by, and the words the voice records.</summary>
public sealed record Clip(string Name, string Words);
