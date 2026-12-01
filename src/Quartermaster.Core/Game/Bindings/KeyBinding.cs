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
    public string Text
    {
        get
        {
            var length = Key.Length;
            foreach (var (modifier, name) in ModifierNames)
            {
                length += Modifiers.HasFlag(modifier) ? name.Length + 1 : 0;
            }

            return string.Create(length, this, static (text, binding) =>
            {
                var at = 0;
                foreach (var (modifier, name) in ModifierNames)
                {
                    if (binding.Modifiers.HasFlag(modifier))
                    {
                        name.CopyTo(text[at..]);
                        at += name.Length;
                        text[at++] = '+';
                    }
                }

                binding.Key.CopyTo(text[at..]);
            });
        }
    }

    /// <summary>
    /// Whether <paramref name="text"/> is a keyboard binding's text, <c>kb1_…</c>, bound or not, rather than
    /// another device's (<c>js1_</c>, <c>mo1_</c>, <c>gp1_</c>).
    /// </summary>
    public static bool IsKeyboard(ReadOnlySpan<char> text) => DeviceEnd(text) > 0;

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

        var rest = text.AsSpan(end);
        var count = 0;
        foreach (var range in rest.Split('+'))
        {
            count += rest[range].Trim().IsEmpty ? 0 : 1;
        }

        if (count == 0)
        {
            return null;
        }

        // A binding of modifiers only (kb1_lshift) is bound to its last one. Only the key is made a string.
        string? key = null;
        var modifiers = ModifierKeys.None;
        var i = 0;
        foreach (var range in rest.Split('+'))
        {
            var part = rest[range].Trim();
            if (part.IsEmpty)
            {
                continue;
            }

            var modifier = ModifierOf(part);
            if (modifier != ModifierKeys.None && (i < count - 1 || key is not null))
            {
                modifiers |= modifier;
            }
            else if (key is null)
            {
                key = Lower(part);
            }
            else
            {
                throw new FormatException($"The binding names two keys: {text}");
            }

            i++;
        }

        return new KeyBinding(key!, modifiers);
    }

    /// <summary><paramref name="part"/> in lower case, made a string once.</summary>
    private static string Lower(ReadOnlySpan<char> part)
    {
        Span<char> lower = part.Length <= 64 ? stackalloc char[part.Length] : new char[part.Length];
        part.ToLowerInvariant(lower);
        return new string(lower);
    }

    /// <summary>
    /// The index after a keyboard's device prefix, <c>kb</c>, its instance and <c>_</c>; -1 for another device.
    /// </summary>
    private static int DeviceEnd(ReadOnlySpan<char> text)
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

    private static ModifierKeys ModifierOf(ReadOnlySpan<char> part)
    {
        foreach (var (modifier, name) in ModifierNames)
        {
            if (part.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return modifier;
            }
        }

        return ModifierKeys.None;
    }
}
