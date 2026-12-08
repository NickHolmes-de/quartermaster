namespace Mags.Voice.Audio;

/// <summary>
/// An audio device Windows has connected, a playback device or a microphone: its ID, its name, and whether it is
/// Windows' default for its use.
/// </summary>
public sealed record AudioDevice(string Id, string Name, bool IsDefault);
