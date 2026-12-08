using Mags.Protocol;

namespace Mags.App;

/// <summary>
/// Registers the overlay's hotkey with Windows, on the tray's window (ADR 0047 "The overlay's hotkey", DATA-27), so that
/// a test stands in for the window. It installs no hook and reads no key but the one registered. Any thread.
/// </summary>
internal interface IHotkeyRegistrar
{
    /// <summary>
    /// Registers <paramref name="hotkey"/>, letting go of the one registered before only once it is, so that a refused
    /// combination leaves the one held as it was.
    /// </summary>
    HotkeyRegistration Register(Hotkey hotkey);

    /// <summary>Lets go of the hotkey registered, if one is.</summary>
    void Unregister();
}
