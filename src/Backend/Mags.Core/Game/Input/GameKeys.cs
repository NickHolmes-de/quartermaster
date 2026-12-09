using Mags.Game.Bindings;

namespace Mags.Game.Input;

/// <summary>
/// The keys as the game names them, for the parts that check a key against the player's bindings: the mute key, a
/// push-to-talk key and the overlay's hotkey (docs/voice-listening.md "Muting the Chat", "Picking a Button";
/// docs/app.md "The Overlay's Hotkey").
/// </summary>
public static class GameKeys
{
    private const ModifierKeys Ctrl = ModifierKeys.LeftCtrl | ModifierKeys.RightCtrl;
    private const ModifierKeys Alt = ModifierKeys.LeftAlt | ModifierKeys.RightAlt;
    private const ModifierKeys Shift = ModifierKeys.LeftShift | ModifierKeys.RightShift;

    /// <summary>The scan code of the key the game names <paramref name="name"/>; null when the app knows none.</summary>
    public static ScanCode? Of(string name) => ScanCodes.TryGet(name, out var code) ? code : null;

    /// <summary>
    /// The first action bound to the key with that scan code, with or without modifiers; null when none is. A key with
    /// two names, as <c>grave</c> and <c>tilde</c>, is found by either.
    /// </summary>
    public static BoundAction? BoundTo(ActionBindings bindings, ushort scanCode, bool extended)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        return bindings.All.FirstOrDefault(action =>
            action.Binding is { } binding
            && ScanCodes.TryGet(binding.Key, out var code)
            && code.Code == scanCode
            && code.IsExtended == extended);
    }

    /// <summary>
    /// The first action bound to the key <paramref name="name"/> with exactly the modifiers given, either side's of each
    /// standing for it, as a hotkey of Windows' takes them; null when none is, or the app knows no such key. A key with
    /// two names is found by either, as <see cref="BoundTo"/> finds it.
    /// </summary>
    public static BoundAction? BoundWith(ActionBindings bindings, string name, bool ctrl, bool alt, bool shift)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        if (Of(name) is not { } key)
        {
            return null;
        }

        return bindings.All.FirstOrDefault(action =>
            action.Binding is { } binding
            && ScanCodes.TryGet(binding.Key, out var code)
            && code.Code == key.Code
            && code.IsExtended == key.IsExtended
            && Held(binding.Modifiers, Ctrl) == ctrl
            && Held(binding.Modifiers, Alt) == alt
            && Held(binding.Modifiers, Shift) == shift);
    }

    /// <summary>
    /// The first action bound to one of the modifiers given as its key, with no modifier the combination does not hold,
    /// so that the game acts on it as the combination is pressed, since a modifier goes down before the key; null when
    /// none is. Either side's binding stands for both, since a hotkey of Windows' takes either side's modifier
    /// (docs/app.md "The Overlay's Hotkey").
    /// </summary>
    public static BoundAction? BoundToModifier(ActionBindings bindings, bool ctrl, bool alt, bool shift)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        var held = (ctrl ? Ctrl : ModifierKeys.None) | (alt ? Alt : ModifierKeys.None) | (shift ? Shift : ModifierKeys.None);
        if (held == ModifierKeys.None)
        {
            return null;
        }

        return bindings.All.FirstOrDefault(action =>
            action.Binding is { } binding
            && (ModifierNamed(binding.Key) & held) != ModifierKeys.None
            && (binding.Modifiers & ~held) == ModifierKeys.None);
    }

    /// <summary>Both sides of the modifier the game names <paramref name="key"/>; none for another key.</summary>
    private static ModifierKeys ModifierNamed(string key) => key switch
    {
        "lctrl" or "rctrl" => Ctrl,
        "lalt" or "ralt" => Alt,
        "lshift" or "rshift" => Shift,
        _ => ModifierKeys.None,
    };

    private static bool Held(ModifierKeys modifiers, ModifierKeys either) => (modifiers & either) != ModifierKeys.None;
}
