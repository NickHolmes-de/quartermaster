using Quartermaster.Game.Input;

namespace Quartermaster.Voice.Buttons;

/// <summary>Who hears a command (docs/voice.md "The Two Modes"): each mode has a button of its own.</summary>
public enum PushToTalkMode
{
    /// <summary>The voice chat is muted while the button is held, so that it does not hear the command.</summary>
    Private,

    /// <summary>The voice chat is left open, so that it hears the command.</summary>
    Shared,
}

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
/// A push-to-talk button the player picked (docs/voice.md "Picking a Button"): a key or a controller's button, each
/// with only its own fields, so that a third kind is a compile error until each rule handles it. Nothing else of the
/// device is kept. The settings keep it flat, and map it once as they are read and written.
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

/// <summary>The button picked is the other mode's already, so it can't be both.</summary>
public sealed record OtherModesButton(PushToTalkMode Mode);

/// <summary>The button picked is the voice chat's mute key, which a private press holds down.</summary>
public sealed record TheMuteKey;

/// <summary>Why a button can't be a mode's push-to-talk button (docs/voice.md "Picking a Button").</summary>
public union ButtonClash(OtherModesButton, TheMuteKey);

/// <summary>
/// The buttons picked for the two modes; either may be null, for a mode left unpicked. It holds the rules between the
/// buttons and the chat's mute key, both ways round, so that the pick and <c>voice mute-key</c> agree: a button can't
/// be the other mode's or the mute key, and a mute key can't be a picked button.
/// </summary>
public sealed record PushToTalkButtons(PushToTalkButton? Private, PushToTalkButton? Shared)
{
    /// <summary>
    /// Why <paramref name="picked"/> can't be <paramref name="mode"/>'s button: it is the other mode's, or the mute key
    /// <paramref name="muteKey"/>; null when it can.
    /// </summary>
    public ButtonClash? Clash(PushToTalkMode mode, PushToTalkButton picked, string muteKey)
    {
        var other = mode == PushToTalkMode.Private ? PushToTalkMode.Shared : PushToTalkMode.Private;
        if ((other == PushToTalkMode.Private ? Private : Shared) is { } otherButton && otherButton.SameButtonAs(picked))
        {
            return new OtherModesButton(other);
        }

        if (picked.IsKey(muteKey))
        {
            return new TheMuteKey();
        }

        return null;
    }

    /// <summary>
    /// The mode whose button is the key <paramref name="key"/>, so that a new mute key is never a picked push-to-talk
    /// button; null when neither is.
    /// </summary>
    public PushToTalkMode? Holding(string key) => Picked().Where(p => p.Button.IsKey(key)).Select(p => (PushToTalkMode?)p.Mode).FirstOrDefault();

    /// <summary>The modes that have a button, with it.</summary>
    public IEnumerable<(PushToTalkMode Mode, PushToTalkButton Button)> Picked()
    {
        if (Private is { } privateButton)
        {
            yield return (PushToTalkMode.Private, privateButton);
        }

        if (Shared is { } sharedButton)
        {
            yield return (PushToTalkMode.Shared, sharedButton);
        }
    }
}
