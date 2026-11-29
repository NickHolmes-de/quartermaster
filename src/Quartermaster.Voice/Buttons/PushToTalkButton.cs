namespace Quartermaster.Voice.Buttons;

/// <summary>Who hears a command (docs/voice.md "The Two Modes"): each mode has a button of its own.</summary>
public enum PushToTalkMode
{
    /// <summary>The voice chat is muted while the button is held, so that it does not hear the command.</summary>
    Private,

    /// <summary>The voice chat is left open, so that it hears the command.</summary>
    Shared,
}

/// <summary>Whether a push-to-talk button is a key or a controller's button.</summary>
public enum ButtonKind
{
    Key,
    Controller,
}

/// <summary>
/// A push-to-talk button the player picked, as the settings keep it (docs/voice.md "Picking a Button"): a key by its
/// scan code and its <c>E0</c> flag, or a controller's button by its device's vendor and product ID, its interface
/// path and the button's usage. Nothing else of the device is kept.
/// </summary>
public sealed record PushToTalkButton
{
    /// <summary>The HID usage page of buttons, which a controller's button is read on.</summary>
    public const ushort ButtonUsagePage = 0x09;

    public ButtonKind Kind { get; init; }

    /// <summary>A key's scan code of set 1, without the <c>E0</c> prefix; 0 for a controller.</summary>
    public ushort ScanCode { get; init; }

    /// <summary>Whether the key sends the <c>E0</c> prefix.</summary>
    public bool Extended { get; init; }

    /// <summary>A controller's vendor ID; 0 for a key.</summary>
    public ushort VendorId { get; init; }

    /// <summary>A controller's product ID; 0 for a key.</summary>
    public ushort ProductId { get; init; }

    /// <summary>
    /// The controller's interface path, which tells two devices of the same model apart; null for a key.
    /// </summary>
    public string? DevicePath { get; init; }

    /// <summary>The button's usage on <see cref="ButtonUsagePage"/>, its number; 0 for a key.</summary>
    public ushort Usage { get; init; }

    public static PushToTalkButton Key(ushort scanCode, bool extended) =>
        new() { Kind = ButtonKind.Key, ScanCode = scanCode, Extended = extended };

    public static PushToTalkButton Controller(ushort vendorId, ushort productId, string? devicePath, ushort usage) =>
        new() { Kind = ButtonKind.Controller, VendorId = vendorId, ProductId = productId, DevicePath = devicePath, Usage = usage };

    /// <summary>
    /// Whether <paramref name="other"/> is the same button, by the key or by the device's model and the usage, so
    /// that a mode can't take the other mode's button.
    /// </summary>
    public bool SameButtonAs(PushToTalkButton other) => Kind switch
    {
        ButtonKind.Key => other.Kind == ButtonKind.Key && other.ScanCode == ScanCode && other.Extended == Extended,
        _ => other.Kind == ButtonKind.Controller
            && other.VendorId == VendorId
            && other.ProductId == ProductId
            && other.Usage == Usage
            && (other.DevicePath is null || DevicePath is null || string.Equals(other.DevicePath, DevicePath, StringComparison.OrdinalIgnoreCase)),
    };
}

/// <summary>The buttons picked for the two modes; either may be null, for a mode left unpicked.</summary>
public sealed record PushToTalkButtons(PushToTalkButton? Private, PushToTalkButton? Shared)
{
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
