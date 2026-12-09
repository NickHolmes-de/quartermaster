using System.ComponentModel;
using System.Windows.Input;
using Avalonia.Input;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// Overlay Hotkey, a section of Key Bindings (ADR 0052, DATA-27): the overlay's hotkey the app
/// holds, a free combination it offers, and "Pick", after which the section's own field takes the next combination
/// pressed in it while it has the focus, and keeps nothing of the keys but the combination. The app registers it, or
/// refuses it, and the section shows what the app answered.
/// </summary>
internal sealed class OverlayHotkeyModel : SectionModel, INotifyPropertyChanged
{
    private AppMessage.OverlayHotkeyState? _state;
    private bool _picking;
    private string _note = "";

    public OverlayHotkeyModel()
        : base(KeySection.OverlayHotkey)
    {
        Pick = new RelayCommand(() =>
        {
            if (Known)
            {
                Picking = true;
                Note = "";
            }
        });
        Clear = new RelayCommand(() =>
        {
            Picking = false;
            HotkeyRequested?.Invoke(null);
        });
        UseFree = new RelayCommand(() =>
        {
            if (_state?.Free is { } free)
            {
                Picking = false;
                HotkeyRequested?.Invoke(free);
            }
        });
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised with the combination the player picked, or null when they cleared it.</summary>
    public event Action<Hotkey?>? HotkeyRequested;

    /// <summary>Waits for the next combination pressed in the page's field.</summary>
    public ICommand Pick { get; }

    /// <summary>Clears the hotkey.</summary>
    public ICommand Clear { get; }

    /// <summary>Picks the free combination the app offers.</summary>
    public ICommand UseFree { get; }

    /// <summary>Whether the app has sent the hotkey's state since the window connected.</summary>
    public bool Known => _state is not null;

    /// <summary>Whether a hotkey is set.</summary>
    public bool IsSet => _state?.Current is not null;

    /// <summary>Whether the page's field waits for a combination.</summary>
    public bool Picking
    {
        get => _picking;
        private set
        {
            if (_picking != value)
            {
                _picking = value;
                Raise(nameof(Picking));
                Raise(nameof(FieldText));
            }
        }
    }

    /// <summary>What the field shows: the hotkey held, none, or that it waits for a press.</summary>
    public string FieldText => (Picking, _state) switch
    {
        (true, _) => "Press the combination…",
        (_, null) => "",
        (_, { Current: { } current }) => current.Text,
        _ => "None",
    };

    /// <summary>The free combination offered, while none is set; empty otherwise.</summary>
    public string FreeText => _state is { Current: null, Free: { } free } ? $"Use {free.Text}" : "";

    /// <summary>Why the last pick was not kept, or the hotkey held was let go; empty when nothing was refused.</summary>
    public string RefusalText => _state switch
    {
        { Refusal: HotkeyRefusal.BoundInGame, BoundTo: var action } =>
            $"The game uses that combination for {action}, so it can't be the hotkey: the game's action would stop working. Pick another.",
        { Refusal: HotkeyRefusal.ModifierBoundInGame, BoundTo: var action } =>
            $"The game uses a modifier of that combination on its own for {action}, so pressing it would set that off in play. Pick another.",
        { Refusal: HotkeyRefusal.TakenByAnotherProgram } => "Another program uses that combination as its own hotkey. Pick another.",
        { Refusal: HotkeyRefusal.NotAllowed } => "That combination can't be a hotkey. Pick another.",
        { Refusal: HotkeyRefusal.NotRegistered } => "Windows did not take that combination. Try again, or pick another.",
        _ => "",
    };

    /// <summary>What the field says of a key it can't take, while picking; empty otherwise.</summary>
    public string Note
    {
        get => _note;
        private set
        {
            if (_note != value)
            {
                _note = value;
                Raise(nameof(Note));
            }
        }
    }

    /// <summary>
    /// A key went down in the page's field: while picking, a combination a hotkey may be is asked for, Escape stops the
    /// pick, and a modifier alone waits for the key. True when the press was the field's, so that it goes no further.
    /// </summary>
    public bool KeyPressed(PhysicalKey key, KeyModifiers modifiers)
    {
        if (!Picking)
        {
            return false;
        }

        if (key == PhysicalKey.Escape)
        {
            Picking = false;
            Note = "";
            return true;
        }

        if (IsModifier(key))
        {
            return true;
        }

        if (NameOf(key) is not { } name)
        {
            Note = "Use a letter, a digit or F1 to F24, with Ctrl, Alt, Shift or Win.";
            return true;
        }

        var hotkey = new Hotkey(
            name,
            modifiers.HasFlag(KeyModifiers.Control),
            modifiers.HasFlag(KeyModifiers.Alt),
            modifiers.HasFlag(KeyModifiers.Shift),
            modifiers.HasFlag(KeyModifiers.Meta));
        if (!hotkey.IsAllowed)
        {
            Note = "A letter or a digit needs Win, or Ctrl or Alt but not both, which is AltGr, so that the hotkey takes nothing you type.";
            return true;
        }

        Picking = false;
        Note = "";
        HotkeyRequested?.Invoke(hotkey);
        return true;
    }

    /// <summary>The field lost the focus, as when the player clicked elsewhere or left the page: the pick stops.</summary>
    public void FieldLeft()
    {
        Picking = false;
        Note = "";
    }

    /// <summary>The pick did not reach the app, since none was connected: the page says so, and shows what it held.</summary>
    public void NotSent() => Note = "The background app did not get it. Try again once it is connected.";

    /// <summary>Shows the hotkey's state the app sent; null while the window waits for it, as after it connected again.</summary>
    public void Show(AppMessage.OverlayHotkeyState? state)
    {
        _state = state;
        if (state is null)
        {
            Picking = false;
        }

        Raise(nameof(Known));
        Raise(nameof(IsSet));
        Raise(nameof(FieldText));
        Raise(nameof(FreeText));
        Raise(nameof(RefusalText));
    }

    /// <summary>
    /// The game's name of <paramref name="key"/>, by its place on the keyboard, for the keys a hotkey may be: a letter,
    /// a digit, or F1 to F24; null for any other.
    /// </summary>
    internal static string? NameOf(PhysicalKey key)
    {
        var name = key.ToString();
        return name switch
        {
            [>= 'A' and <= 'Z'] => name.ToLowerInvariant(),
            ['D', 'i', 'g', 'i', 't', >= '0' and <= '9'] => name[^1..],
            ['F', ..] when name.Length is 2 or 3 && new Hotkey(name.ToLowerInvariant(), false, false, false, false).IsAllowed => name.ToLowerInvariant(),
            _ => null,
        };
    }

    private static bool IsModifier(PhysicalKey key) => key is PhysicalKey.ControlLeft or PhysicalKey.ControlRight
        or PhysicalKey.AltLeft or PhysicalKey.AltRight or PhysicalKey.ShiftLeft or PhysicalKey.ShiftRight
        or PhysicalKey.MetaLeft or PhysicalKey.MetaRight;

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
