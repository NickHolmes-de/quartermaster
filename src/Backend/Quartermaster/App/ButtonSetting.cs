using Quartermaster.Voice.Buttons;

namespace Quartermaster.App;

/// <summary>Whether a button in the settings file is a key or a controller's button.</summary>
internal enum ButtonKind
{
    Key,
    Controller,
}

/// <summary>
/// A push-to-talk button as the settings file keeps it: flat, with every kind's fields and 0 or null for the other
/// kind's, so that a file written before <see cref="PushToTalkButton"/> was a union reads unchanged
/// (docs/app-files.md "The Settings"). It is mapped to the union once, as the file is read, and back as it is written.
/// </summary>
internal sealed record ButtonSetting
{
    public ButtonKind Kind { get; init; }

    /// <summary>A key's scan code of set 1, without the <c>E0</c> prefix; 0 for a controller.</summary>
    public ushort ScanCode { get; init; }

    /// <summary>Whether the key sends the <c>E0</c> prefix.</summary>
    public bool Extended { get; init; }

    /// <summary>A controller's vendor ID; 0 for a key.</summary>
    public ushort VendorId { get; init; }

    /// <summary>A controller's product ID; 0 for a key.</summary>
    public ushort ProductId { get; init; }

    /// <summary>The controller's interface path; null for a key.</summary>
    public string? DevicePath { get; init; }

    /// <summary>The controller button's usage; 0 for a key.</summary>
    public ushort Usage { get; init; }

    /// <summary>The button the file names; internal, so that the JSON leaves it out.</summary>
    internal PushToTalkButton Button =>
        Kind == ButtonKind.Key
            ? PushToTalkButton.Key(ScanCode, Extended)
            : PushToTalkButton.Controller(VendorId, ProductId, DevicePath, Usage);

    /// <summary>A button as the file keeps it.</summary>
    public static ButtonSetting Of(PushToTalkButton button) => button switch
    {
        KeyButton key => new() { Kind = ButtonKind.Key, ScanCode = key.ScanCode, Extended = key.Extended },
        ControllerButton controller => new()
        {
            Kind = ButtonKind.Controller,
            VendorId = controller.VendorId,
            ProductId = controller.ProductId,
            DevicePath = controller.DevicePath,
            Usage = controller.Usage,
        },
    };
}
