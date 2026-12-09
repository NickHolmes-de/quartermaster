using Mags.Game.Input;
using Mags.Protocol;

namespace Mags.App;

/// <summary>
/// Whether a key event or a <c>WM_HOTKEY</c> is a new press of the overlay's hotkey (docs/app.md "The Overlay's
/// Hotkey"). Both paths act through one state: a press from either counts only while the combination's key is not
/// already held, and marks it held, and Raw Input's up of the key clears it, so that a press counts once whichever path
/// saw it, and a key the keyboard repeats while held is no new press. A <c>WM_HOTKEY</c> after one counted by
/// <c>WM_HOTKEY</c> counts, since Raw Input may never see that key's up. It keeps the combination, whether its key is held, and
/// whether each modifier is held, from the modifiers' own key events; nothing of any other key (DATA-27). Any thread.
/// </summary>
internal sealed class HotkeyPresses
{
    // The modifiers' keys by scan code, as Raw Input reports them. A Shift with E0 is the fake Shift the keyboard sends
    // around some extended keys, not a key the player holds, so it is none.
    private const ushort CtrlCode = 0x1D;
    private const ushort AltCode = 0x38;
    private const ushort LeftShiftCode = 0x2A;
    private const ushort RightShiftCode = 0x36;
    private const ushort LeftWinCode = 0x5B;
    private const ushort RightWinCode = 0x5C;

    private readonly Lock _gate = new();
    private Combination? _combination;

    // Whether Raw Input saw the combination's key go down and not yet up, so that its repeat is told from a press.
    private bool _keyDown;

    // Whether a press of the combination was counted, by either path, and its key not yet seen up.
    private bool _keyHeld;

    // Whether that press came from WM_HOTKEY, whose key's up Raw Input may never see, as with no reader running or an
    // elevated window in front, which Raw Input is not given; then the next WM_HOTKEY, which MOD_NOREPEAT makes a new
    // press, counts.
    private bool _countedByHotkey;
    private Modifier _held;

    [Flags]
    private enum Modifier
    {
        None = 0,
        LeftCtrl = 1 << 0,
        RightCtrl = 1 << 1,
        LeftAlt = 1 << 2,
        RightAlt = 1 << 3,
        LeftShift = 1 << 4,
        RightShift = 1 << 5,
        LeftWin = 1 << 6,
        RightWin = 1 << 7,
    }

    /// <summary>
    /// Matches <paramref name="hotkey"/> from now on, with its key not held; nothing when the app knows no scan code for
    /// its key. The combination already set keeps its key's state, so that a key held as it is set again is no new
    /// press. Whether each modifier is held is kept, since it does not depend on the combination.
    /// </summary>
    public void Set(Hotkey? hotkey)
    {
        var combination = hotkey is not null && GameKeys.Of(hotkey.Key) is { } key
            ? new Combination(key.Code, key.IsExtended, hotkey.Ctrl, hotkey.Alt, hotkey.Shift, hotkey.Win)
            : null;
        lock (_gate)
        {
            if (combination == _combination)
            {
                return;
            }

            _combination = combination;
            _keyDown = false;
            _keyHeld = false;
        }
    }

    /// <summary>Matches nothing, and forgets whether a modifier is held, since no key is read until the next <see cref="Set"/>.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _combination = null;
            _keyDown = false;
            _keyHeld = false;
            _held = Modifier.None;
        }
    }

    /// <summary>
    /// Takes a key event from Raw Input: true when it is a press of the combination, its key going down while not held,
    /// with exactly its modifiers held, either side's of each standing for it. A modifier's event changes only whether
    /// it is held; any other key is dropped.
    /// </summary>
    public bool Key(ushort scanCode, bool extended, bool down)
    {
        lock (_gate)
        {
            if (ModifierOf(scanCode, extended) is var modifier and not Modifier.None)
            {
                _held = down ? _held | modifier : _held & ~modifier;
            }

            if (_combination is not { } combination || scanCode != combination.Code || extended != combination.Extended)
            {
                return false;
            }

            if (!down)
            {
                _keyDown = false;
                _keyHeld = false;
                return false;
            }

            // A down of the key already down is the keyboard's repeat, which is no press, as with MOD_NOREPEAT.
            var repeat = _keyDown;
            _keyDown = true;
            if (repeat || _keyHeld || !combination.Matches(_held))
            {
                return false;
            }

            _keyHeld = true;
            _countedByHotkey = false;
            return true;
        }
    }

    /// <summary>
    /// Takes a <c>WM_HOTKEY</c> of the combination, which Windows matched: true unless Raw Input counted the press
    /// already, its key not yet seen up, and then it is marked held. One that follows another <c>WM_HOTKEY</c> counts,
    /// since <c>MOD_NOREPEAT</c> sends none for a repeat.
    /// </summary>
    public bool Hotkey()
    {
        lock (_gate)
        {
            if (_combination is null || (_keyHeld && !_countedByHotkey))
            {
                return false;
            }

            _keyHeld = true;
            _countedByHotkey = true;
            return true;
        }
    }

    private static Modifier ModifierOf(ushort scanCode, bool extended) => (scanCode, extended) switch
    {
        (CtrlCode, false) => Modifier.LeftCtrl,
        (CtrlCode, true) => Modifier.RightCtrl,
        (AltCode, false) => Modifier.LeftAlt,
        (AltCode, true) => Modifier.RightAlt,
        (LeftShiftCode, false) => Modifier.LeftShift,
        (RightShiftCode, false) => Modifier.RightShift,
        (LeftWinCode, true) => Modifier.LeftWin,
        (RightWinCode, true) => Modifier.RightWin,
        _ => Modifier.None,
    };

    private sealed record Combination(ushort Code, bool Extended, bool Ctrl, bool Alt, bool Shift, bool Win)
    {
        public bool Matches(Modifier held) =>
            Ctrl == ((held & (Modifier.LeftCtrl | Modifier.RightCtrl)) != 0)
            && Alt == ((held & (Modifier.LeftAlt | Modifier.RightAlt)) != 0)
            && Shift == ((held & (Modifier.LeftShift | Modifier.RightShift)) != 0)
            && Win == ((held & (Modifier.LeftWin | Modifier.RightWin)) != 0);
    }
}
