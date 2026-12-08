using System.Globalization;
using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>
/// A combination of keys, as the overlay's hotkey (ADR 0047 "The overlay's hotkey"): the <paramref name="Key"/>, as the
/// game names it, by its place on the keyboard, and the modifiers held with it. Ctrl, Alt and Shift stand for either
/// side's, as Windows' hotkeys take them.
/// </summary>
/// <param name="Key">The key as the game names it: a letter <c>a</c> to <c>z</c>, a digit <c>0</c> to <c>9</c>, or <c>f1</c> to <c>f24</c>.</param>
public sealed record Hotkey(string Key, bool Ctrl, bool Alt, bool Shift, bool Win)
{
    /// <summary>
    /// Whether the combination may be a hotkey: its key is a letter, a digit or a function key, and a letter or a digit
    /// is held with Win, or with Ctrl or Alt but not both, so that the hotkey never takes a character the player types
    /// elsewhere: Windows reports AltGr, which types characters on many layouts, as Ctrl and Alt together.
    /// </summary>
    [JsonIgnore]
    public bool IsAllowed => Key is { } key && (IsFunctionKey(key) || (IsCharacterKey(key) && (Win || Ctrl != Alt)));

    /// <summary>The combination as a player reads it: <c>Ctrl+Alt+O</c>, <c>F9</c>.</summary>
    [JsonIgnore]
    public string Text =>
        (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + (Win ? "Win+" : "") + Key.ToUpperInvariant();

    /// <summary>Whether <paramref name="key"/> is <c>f1</c> to <c>f24</c>.</summary>
    private static bool IsFunctionKey(string key) =>
        key.Length is 2 or 3 && key[0] == 'f' && key[1] != '0'
        && int.TryParse(key.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number is >= 1 and <= 24;

    /// <summary>Whether <paramref name="key"/> is one letter <c>a</c> to <c>z</c> or one digit.</summary>
    private static bool IsCharacterKey(string key) => key.Length == 1 && (char.IsAsciiLetterLower(key[0]) || char.IsAsciiDigit(key[0]));
}
