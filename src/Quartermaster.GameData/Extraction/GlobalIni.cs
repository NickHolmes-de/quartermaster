namespace Quartermaster.GameData.Extraction;

/// <summary>
/// The game's English text, <c>Data\Localization\english\global.ini</c>: <c>key=value</c> lines, by which a
/// locale such as <c>@Stanton1b</c> becomes the name the game shows (docs/bindings.md "The Table").
/// </summary>
internal sealed class GlobalIni
{
    private readonly Dictionary<string, string> _text;

    private GlobalIni(Dictionary<string, string> text) => _text = text;

    /// <summary>
    /// The text of the file. A key may carry a suffix after a comma (<c>ASD_01,P=01</c>), which is not part of it.
    /// The first of two lines with one key wins, as in the game.
    /// </summary>
    public static GlobalIni Parse(string ini)
    {
        var text = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // The game's file starts with a byte-order mark, which a decoder of the bytes leaves in.
        foreach (var line in ini.AsSpan().TrimStart('﻿').EnumerateLines())
        {
            var equals = line.IndexOf('=');
            if (equals <= 0)
            {
                continue;
            }

            var key = line[..equals];
            var comma = key.IndexOf(',');
            if (comma >= 0)
            {
                key = key[..comma];
            }

            text.TryAdd(key.Trim().ToString(), line[(equals + 1)..].Trim().ToString());
        }

        return new GlobalIni(text);
    }

    /// <summary>
    /// The text a locale names, <c>@Stanton1b</c> giving <c>microTech</c>; null when it is no locale, or one the
    /// file lacks or leaves empty.
    /// </summary>
    public string? Resolve(string locale) =>
        locale.StartsWith('@') && _text.TryGetValue(locale[1..], out var text) && text.Length > 0 ? text : null;
}
