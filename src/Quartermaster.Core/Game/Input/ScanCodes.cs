using Quartermaster.Game.Bindings;

namespace Quartermaster.Game.Input;

/// <summary>
/// A key's scan code, as <c>SendInput</c> takes it with the scan-code flag.
/// </summary>
/// <param name="Name">The game's name for the key: <c>n</c>, <c>lalt</c>, <c>np_5</c>.</param>
/// <param name="Code">The scan code of set 1, without the <c>E0</c> prefix.</param>
/// <param name="IsExtended">Whether the key sends the <c>E0</c> prefix, given to <c>SendInput</c> as the extended-key flag.</param>
public readonly record struct ScanCode(string Name, ushort Code, bool IsExtended);

/// <summary>
/// A binding that can be sent: its key and its modifiers as scan codes, the modifiers in the order they go down.
/// </summary>
internal sealed record SendableKey(ScanCode Key, IReadOnlyList<ScanCode> Modifiers);

/// <summary>
/// The scan code of each key the game names, on the keyboard's position, whatever the layout
/// (docs/bindings.md "Sending"). Mouse inputs and keys the table lacks have none, and can't be sent.
/// </summary>
internal static class ScanCodes
{
    private static readonly Dictionary<string, ScanCode> ByName = Build();

    /// <summary>The modifiers in the order they go down: shift, then ctrl, then alt.</summary>
    private static readonly (ModifierKeys Modifier, string Name)[] ModifierOrder =
    [
        (ModifierKeys.LeftShift, "lshift"),
        (ModifierKeys.RightShift, "rshift"),
        (ModifierKeys.LeftCtrl, "lctrl"),
        (ModifierKeys.RightCtrl, "rctrl"),
        (ModifierKeys.LeftAlt, "lalt"),
        (ModifierKeys.RightAlt, "ralt"),
    ];

    /// <summary>The scan code of the key the game names <paramref name="name"/>.</summary>
    public static bool TryGet(string name, out ScanCode code) => ByName.TryGetValue(name, out code);

    /// <summary>
    /// The binding's key and modifiers as scan codes; null when its key has none, such as a mouse input.
    /// </summary>
    public static SendableKey? Of(KeyBinding binding)
    {
        if (!TryGet(binding.Key, out var key))
        {
            return null;
        }

        var modifiers = new List<ScanCode>();
        foreach (var (modifier, name) in ModifierOrder)
        {
            if (binding.Modifiers.HasFlag(modifier))
            {
                modifiers.Add(ByName[name]);
            }
        }

        return new SendableKey(key, modifiers);
    }

    private static Dictionary<string, ScanCode> Build()
    {
        var codes = new Dictionary<string, ScanCode>(StringComparer.Ordinal);
        void Add(string name, ushort code, bool extended = false) => codes.Add(name, new ScanCode(name, code, extended));

        // The main block, row by row.
        Add("escape", 0x01);
        string[] digits = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "0"];
        for (var i = 0; i < digits.Length; i++)
        {
            Add(digits[i], (ushort)(0x02 + i));
        }

        Add("minus", 0x0C);
        Add("equals", 0x0D);
        Add("backspace", 0x0E);
        Add("tab", 0x0F);
        AddRow(Add, "qwertyuiop", 0x10);
        Add("lbracket", 0x1A);
        Add("rbracket", 0x1B);
        Add("enter", 0x1C);
        Add("lctrl", 0x1D);
        AddRow(Add, "asdfghjkl", 0x1E);
        Add("semicolon", 0x27);
        Add("apostrophe", 0x28);
        Add("grave", 0x29);
        Add("tilde", 0x29);
        Add("lshift", 0x2A);
        Add("backslash", 0x2B);
        AddRow(Add, "zxcvbnm", 0x2C);
        Add("comma", 0x33);
        Add("period", 0x34);
        Add("slash", 0x35);
        Add("rshift", 0x36);
        Add("lalt", 0x38);
        Add("space", 0x39);
        Add("capslock", 0x3A);
        Add("oem_102", 0x56);

        // The function keys.
        for (var i = 1; i <= 10; i++)
        {
            Add($"f{i}", (ushort)(0x3A + i));
        }

        Add("f11", 0x57);
        Add("f12", 0x58);
        // F13 to F23 follow each other from 0x64; F24 is 0x76.
        for (var i = 13; i <= 23; i++)
        {
            Add($"f{i}", (ushort)(0x64 + i - 13));
        }

        Add("f24", 0x76);
        Add("scrolllock", 0x46);

        // The number pad.
        Add("np_multiply", 0x37);
        Add("np_7", 0x47);
        Add("np_8", 0x48);
        Add("np_9", 0x49);
        Add("np_subtract", 0x4A);
        Add("np_4", 0x4B);
        Add("np_5", 0x4C);
        Add("np_6", 0x4D);
        Add("np_add", 0x4E);
        Add("np_1", 0x4F);
        Add("np_2", 0x50);
        Add("np_3", 0x51);
        Add("np_0", 0x52);
        Add("np_period", 0x53);
        Add("np_enter", 0x1C, extended: true);
        Add("np_divide", 0x35, extended: true);

        // The keys with the E0 prefix.
        Add("rctrl", 0x1D, extended: true);
        Add("ralt", 0x38, extended: true);
        Add("print", 0x37, extended: true);
        Add("home", 0x47, extended: true);
        Add("up", 0x48, extended: true);
        Add("pgup", 0x49, extended: true);
        Add("left", 0x4B, extended: true);
        Add("right", 0x4D, extended: true);
        Add("end", 0x4F, extended: true);
        Add("down", 0x50, extended: true);
        Add("pgdn", 0x51, extended: true);
        Add("insert", 0x52, extended: true);
        Add("delete", 0x53, extended: true);
        Add("lwin", 0x5B, extended: true);
        Add("rwin", 0x5C, extended: true);
        Add("apps", 0x5D, extended: true);
        return codes;
    }

    /// <summary>Adds the letters of one row, whose scan codes follow each other from <paramref name="first"/>.</summary>
    private static void AddRow(Action<string, ushort, bool> add, string letters, ushort first)
    {
        for (var i = 0; i < letters.Length; i++)
        {
            add(letters.Substring(i, 1), (ushort)(first + i), false);
        }
    }
}
