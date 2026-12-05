namespace Quartermaster.Voice.Recognition;

/// <summary>A file the app loads native code or data from, named by its SHA-256 (DEV-13).</summary>
public sealed record PinnedFile(string Name, string Sha256);
