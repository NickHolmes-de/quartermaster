namespace Quartermaster.Voice.Speaking;

/// <summary>A playback device Windows has connected: its ID, its name, and whether it is Windows' default.</summary>
public sealed record PlaybackDevice(string Id, string Name, bool IsDefault);
