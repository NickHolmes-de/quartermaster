namespace Quartermaster.DefaultBindings.Profile;

/// <summary>
/// The game's English text, from <c>Data\Localization\english\global.ini</c>, by which the profile's
/// <c>@ui_…</c> references become the names the game shows (docs/bindings.md "The Table").
/// </summary>
internal sealed class Labels
{
    private readonly Dictionary<string, string> _text;

    private Labels(Dictionary<string, string> text) => _text = text;

    /// <summary>
    /// No text at all, so that every reference resolves to nothing.
    /// </summary>
    public static Labels Empty { get; } = new([]);

    /// <summary>
    /// The text of an <c>.ini</c> file of <c>key=value</c> lines. A key may carry a suffix after a comma
    /// (<c>ASD_01,P=01</c>), which is not part of it. The first of two lines with one key wins, as in the game.
    /// </summary>
    public static Labels Parse(string ini)
    {
        ArgumentNullException.ThrowIfNull(ini);
        var text = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // The game's file starts with a byte-order mark, which a decoder of the bytes leaves in.
        foreach (var line in ini.AsSpan().TrimStart('\uFEFF').EnumerateLines())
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

        return new Labels(text);
    }

    /// <summary>
    /// The text a profile's reference names: <c>@ui_CIEject</c> gives <c>Eject</c>. A reference the file does
    /// not hold, and no reference, give an empty text; a value that is no reference is itself.
    /// </summary>
    public string Resolve(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return "";
        }

        if (!reference.StartsWith('@'))
        {
            return reference.Trim();
        }

        return _text.GetValueOrDefault(reference[1..], "");
    }
}
