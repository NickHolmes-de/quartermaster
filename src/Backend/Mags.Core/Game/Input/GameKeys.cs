using Mags.Game.Bindings;

namespace Mags.Game.Input;

/// <summary>
/// The keys as the game names them, for the parts that check a key against the player's bindings: the mute key and
/// a push-to-talk key (docs/voice-listening.md "Muting the Chat", "Picking a Button").
/// </summary>
public static class GameKeys
{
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
            && Held(binding.Modifiers, ModifierKeys.LeftCtrl | ModifierKeys.RightCtrl) == ctrl
            && Held(binding.Modifiers, ModifierKeys.LeftAlt | ModifierKeys.RightAlt) == alt
            && Held(binding.Modifiers, ModifierKeys.LeftShift | ModifierKeys.RightShift) == shift);
    }

    private static bool Held(ModifierKeys modifiers, ModifierKeys either) => (modifiers & either) != ModifierKeys.None;
}
