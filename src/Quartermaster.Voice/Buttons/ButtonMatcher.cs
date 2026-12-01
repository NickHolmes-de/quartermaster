namespace Quartermaster.Voice.Buttons;

/// <summary>A game controller Raw Input reports, by its handle, model and interface path.</summary>
/// <param name="Handle">Raw Input's handle of the device, which lasts while it is connected.</param>
internal readonly record struct ControllerDevice(nint Handle, ushort VendorId, ushort ProductId, string Path);

/// <summary>What happened to a push-to-talk button.</summary>
public enum ButtonEventKind
{
    Pressed,
    Released,

    /// <summary>The button's device went away, so that the button can't be held.</summary>
    DeviceMissing,

    /// <summary>The button's device came back.</summary>
    DeviceBack,
}

/// <summary>A push-to-talk button pressed or released, or its device gone or back.</summary>
public readonly record struct ButtonEvent(PushToTalkMode Mode, ButtonEventKind Kind);

/// <summary>
/// Turns what Raw Input reports into the picked buttons' presses and releases (docs/voice.md "Reading the Button").
/// It keeps only whether each picked button is held and which device is each controller button's, so that any
/// other key or button is dropped at once and nothing of it is kept or passed on (DATA-21). It is not thread-safe:
/// the reader calls it on voice's own thread.
/// </summary>
internal sealed class ButtonMatcher
{
    private readonly (PushToTalkMode Mode, PushToTalkButton Button)[] _buttons;
    private readonly bool[] _held;

    // Each controller button's device among those present; 0 while none is.
    private readonly nint[] _device;

    // Whether each controller button's device was missing at the last change, so that the first change that finds
    // none says so, and one that finds it again says it is back.
    private readonly bool[] _missing;

    public ButtonMatcher(PushToTalkButtons buttons)
    {
        ArgumentNullException.ThrowIfNull(buttons);
        _buttons = [.. buttons.Picked()];
        _held = new bool[_buttons.Length];
        _device = new nint[_buttons.Length];
        _missing = new bool[_buttons.Length];
    }

    /// <summary>Whether any picked button is a key, so that the reader registers the keyboard only when one is.</summary>
    public bool WatchesKeys => _buttons.Any(b => b.Button.Kind == ButtonKind.Key);

    /// <summary>Whether any picked button is a controller's, so that the reader registers controllers only when one is.</summary>
    public bool WatchesControllers => _buttons.Any(b => b.Button.Kind == ButtonKind.Controller);

    /// <summary>
    /// A key went down or up. Gives the press or release of a picked key, and nothing for any other key or for a
    /// down the keyboard repeats while the key is held.
    /// </summary>
    public IReadOnlyList<ButtonEvent> Key(ushort scanCode, bool extended, bool down)
    {
        List<ButtonEvent>? events = null;
        for (var i = 0; i < _buttons.Length; i++)
        {
            var button = _buttons[i].Button;
            if (button.Kind == ButtonKind.Key && button.ScanCode == scanCode && button.Extended == extended)
            {
                Change(i, down, ref events);
            }
        }

        return events ?? (IReadOnlyList<ButtonEvent>)[];
    }

    /// <summary>
    /// Whether a report of the device with <paramref name="handle"/> is to be read at all: only a device that holds a
    /// picked button is, so that any other device's report is dropped unread.
    /// </summary>
    public bool Watches(nint handle) => handle != 0 && Array.IndexOf(_device, handle) >= 0;

    /// <summary>
    /// The buttons a report of the device with <paramref name="handle"/> gives as held, as usages on
    /// <see cref="PushToTalkButton.ButtonUsagePage"/>. Gives each picked button's change, and nothing else.
    /// </summary>
    public IReadOnlyList<ButtonEvent> Report(nint handle, ReadOnlySpan<ushort> held)
    {
        List<ButtonEvent>? events = null;
        for (var i = 0; i < _buttons.Length; i++)
        {
            if (_device[i] == handle && handle != 0)
            {
                Change(i, held.Contains(_buttons[i].Button.Usage), ref events);
            }
        }

        return events ?? (IReadOnlyList<ButtonEvent>)[];
    }

    /// <summary>
    /// The controllers present now, at the start and after each device change. Each controller button takes the
    /// device with its interface path, or else the first of its model, as after a move to another USB port. Gives a
    /// button whose device went away (released first if it was held) or came back.
    /// </summary>
    public IReadOnlyList<ButtonEvent> Devices(IReadOnlyList<ControllerDevice> present)
    {
        ArgumentNullException.ThrowIfNull(present);
        List<ButtonEvent>? events = null;
        for (var i = 0; i < _buttons.Length; i++)
        {
            var (mode, button) = _buttons[i];
            if (button.Kind != ButtonKind.Controller)
            {
                continue;
            }

            var found = Find(button, present);
            if (found != _device[i])
            {
                // Another device, or none: the button held on the last one is released.
                Change(i, held: false, ref events);
            }

            if (found == 0 && !_missing[i])
            {
                _missing[i] = true;
                (events ??= []).Add(new ButtonEvent(mode, ButtonEventKind.DeviceMissing));
            }
            else if (found != 0 && _missing[i])
            {
                _missing[i] = false;
                (events ??= []).Add(new ButtonEvent(mode, ButtonEventKind.DeviceBack));
            }

            _device[i] = found;
        }

        return events ?? (IReadOnlyList<ButtonEvent>)[];
    }

    private static nint Find(PushToTalkButton button, IReadOnlyList<ControllerDevice> present)
    {
        nint sameModel = 0;
        foreach (var device in present)
        {
            if (device.VendorId != button.VendorId || device.ProductId != button.ProductId)
            {
                continue;
            }

            if (button.DevicePath is { } path && string.Equals(device.Path, path, StringComparison.OrdinalIgnoreCase))
            {
                return device.Handle;
            }

            if (sameModel == 0)
            {
                sameModel = device.Handle;
            }
        }

        return sameModel;
    }

    private void Change(int index, bool held, ref List<ButtonEvent>? events)
    {
        if (_held[index] == held)
        {
            return;
        }

        _held[index] = held;
        (events ??= []).Add(new ButtonEvent(_buttons[index].Mode, held ? ButtonEventKind.Pressed : ButtonEventKind.Released));
    }
}
