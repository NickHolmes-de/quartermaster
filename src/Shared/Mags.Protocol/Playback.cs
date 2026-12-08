namespace Mags.Protocol;

/// <summary>
/// A connected playback device the Speaking page offers (docs/voice-speaking.md "Where the App Speaks"): its Windows
/// <paramref name="Id"/>, which <see cref="UiMessage.SetPlaybackDevice"/> names, its <paramref name="Name"/>, and whether
/// it is Windows' default. Neither the name nor the ID is logged.
/// </summary>
public sealed record PlaybackOption(string Id, string Name, bool IsDefault);
