namespace Quartermaster.Game.Bindings;

/// <summary>
/// The modifier keys held with a binding's key, as the game names them (<c>lshift</c>, <c>ralt</c>).
/// </summary>
[Flags]
public enum ModifierKeys
{
    None = 0,
    LeftShift = 1,
    RightShift = 2,
    LeftCtrl = 4,
    RightCtrl = 8,
    LeftAlt = 16,
    RightAlt = 32,
}

/// <summary>
/// A keyboard binding: one key, and the modifiers held with it (docs/bindings.md "The Binding Text").
/// </summary>
/// <param name="Key">The game's name for the key, in lower case: <c>n</c>, <c>np_5</c>, <c>f6</c>, <c>lshift</c>, <c>mouse2</c>.</param>
/// <param name="Modifiers">The modifiers held with it.</param>
public sealed record KeyBinding(string Key, ModifierKeys Modifiers)
{
    private const string KeyboardPrefix = "kb";

    private static readonly (ModifierKeys Modifier, string Name)[] ModifierNames =
    [
        (ModifierKeys.LeftShift, "lshift"),
        (ModifierKeys.RightShift, "rshift"),
        (ModifierKeys.LeftCtrl, "lctrl"),
        (ModifierKeys.RightCtrl, "rctrl"),
        (ModifierKeys.LeftAlt, "lalt"),
        (ModifierKeys.RightAlt, "ralt"),
    ];

    /// <summary>
    /// The binding as the game writes it, without the device: its modifiers in the order shift, ctrl, alt,
    /// then the key, joined by <c>+</c> (<c>lshift+lalt+n</c>), so that the log and a command can show it.
    /// </summary>
    public string Text =>
        string.Join('+', ModifierNames.Where(m => Modifiers.HasFlag(m.Modifier)).Select(m => m.Name).Append(Key));

    /// <summary>
    /// Whether <paramref name="text"/> is a keyboard binding's text, <c>kb1_…</c>, bound or not, rather than
    /// another device's (<c>js1_</c>, <c>mo1_</c>, <c>gp1_</c>).
    /// </summary>
    public static bool IsKeyboard(string text) => DeviceEnd(text) > 0;

    /// <summary>
    /// The binding the game's text writes, such as <c>kb1_lalt+n</c> or <c>kb1_u+lshift</c>, with its
    /// modifiers on either side of the key; null for no keyboard binding: an empty text, a blank one
    /// (<c>kb1_ </c>, which the player's file writes for a binding the player cleared), or another device's.
    /// </summary>
    /// <exception cref="FormatException">The text is a keyboard binding that names two keys.</exception>
    public static KeyBinding? Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var end = DeviceEnd(text);
        if (end < 0)
        {
            return null;
        }

        var parts = text[end..].Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return null;
        }

        // A binding of modifiers only (kb1_lshift) is bound to its last one.
        string? key = null;
        var modifiers = ModifierKeys.None;
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i].ToLowerInvariant();
            var modifier = ModifierOf(part);
            if (modifier != ModifierKeys.None && (i < parts.Length - 1 || key is not null))
            {
                modifiers |= modifier;
            }
            else if (key is null)
            {
                key = part;
            }
            else
            {
                throw new FormatException($"The binding names two keys: {text}");
            }
        }

        return new KeyBinding(key!, modifiers);
    }

    /// <summary>
    /// The index after a keyboard's device prefix, <c>kb</c>, its instance and <c>_</c>; -1 for another device.
    /// </summary>
    private static int DeviceEnd(string text)
    {
        if (!text.StartsWith(KeyboardPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return -1;
        }

        var i = KeyboardPrefix.Length;
        while (i < text.Length && char.IsAsciiDigit(text[i]))
        {
            i++;
        }

        return i > KeyboardPrefix.Length && i < text.Length && text[i] == '_' ? i + 1 : -1;
    }

    private static ModifierKeys ModifierOf(string part) => part switch
    {
        "lshift" => ModifierKeys.LeftShift,
        "rshift" => ModifierKeys.RightShift,
        "lctrl" => ModifierKeys.LeftCtrl,
        "rctrl" => ModifierKeys.RightCtrl,
        "lalt" => ModifierKeys.LeftAlt,
        "ralt" => ModifierKeys.RightAlt,
        _ => ModifierKeys.None,
    };
}
