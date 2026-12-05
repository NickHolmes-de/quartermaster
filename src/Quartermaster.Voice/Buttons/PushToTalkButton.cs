using Quartermaster.Game.Input;

namespace Quartermaster.Voice.Buttons;

/// <summary>A key, by its scan code of set 1 without the <c>E0</c> prefix, and whether it sends that prefix.</summary>
public sealed record KeyButton(ushort ScanCode, bool Extended);

/// <summary>
/// A controller's button, by its device's vendor and product ID, the device's interface path, which tells two devices
/// of the same model apart (null when it was not read), and the button's usage on <see cref="UsagePage"/>, its number.
/// </summary>
public sealed record ControllerButton(ushort VendorId, ushort ProductId, string? DevicePath, ushort Usage)
{
    /// <summary>The HID usage page of buttons, which a controller's button is read on.</summary>
    public const ushort UsagePage = 0x09;
}

/// <summary>
/// A push-to-talk button the player picked (docs/voice-listening.md "Picking a Button"): a key or a controller's
/// button, each with only its own fields, so that a third kind is a compile error until each rule handles it. Nothing
/// else of the device is kept. The settings keep it flat, and map it once as they are read and written.
/// </summary>
public union PushToTalkButton(KeyButton, ControllerButton)
{
    public static PushToTalkButton Key(ushort scanCode, bool extended) => new KeyButton(scanCode, extended);

    public static PushToTalkButton Controller(ushort vendorId, ushort productId, string? devicePath, ushort usage) =>
        new ControllerButton(vendorId, productId, devicePath, usage);

    /// <summary>
    /// Whether <paramref name="other"/> is the same button, by the key or by the device's model and the usage, so
    /// that a mode can't take the other mode's button.
    /// </summary>
    public bool SameButtonAs(PushToTalkButton other) => (this, other) switch
    {
        (KeyButton key, KeyButton otherKey) => key == otherKey,
        (ControllerButton button, ControllerButton otherButton) =>
            otherButton.VendorId == button.VendorId
            && otherButton.ProductId == button.ProductId
            && otherButton.Usage == button.Usage
            && (otherButton.DevicePath is null || button.DevicePath is null || string.Equals(otherButton.DevicePath, button.DevicePath, StringComparison.OrdinalIgnoreCase)),
        (KeyButton, ControllerButton) or (ControllerButton, KeyButton) => false,
    };

    /// <summary>Whether this is the key the game names <paramref name="key"/>, as the mute key is named: <c>f13</c>.</summary>
    public bool IsKey(string key) => this switch
    {
        KeyButton button => GameKeys.Of(key) is { } code && code.Code == button.ScanCode && code.IsExtended == button.Extended,
        ControllerButton => false,
    };
}
