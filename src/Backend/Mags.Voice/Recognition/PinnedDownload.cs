namespace Mags.Voice.Recognition;

/// <summary>
/// Where a pinned file is fetched from on the player's consent, and its size, which bounds what is written (docs/voice.md "Setting Voice Up",
/// CLOUD-12). The address is a constant beside the pin, so that moving the pin moves it too.
/// </summary>
public sealed record PinnedDownload(PinnedFile File, Uri Address, long Size);
