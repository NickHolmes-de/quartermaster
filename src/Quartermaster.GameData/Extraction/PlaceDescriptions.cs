using System.Text.RegularExpressions;
using Quartermaster.Text;

namespace Quartermaster.GameData.Extraction;

/// <summary>
/// A place's own description, as the store keeps it (docs/locations.md "What Is Kept"): the starmap's text, cleaned of
/// its markup and of GAME-13's characters, capped at 300 characters, and kept only when fewer than 3 places share it,
/// so that a template text gives nothing.
/// </summary>
internal static partial class PlaceDescriptions
{
    /// <summary>A text this many places share, or more, is a template, and is kept for none of them.</summary>
    public const int Shared = 3;

    /// <summary>
    /// <paramref name="text"/> cleaned: a literal <c>\n</c> made a space, a tag in <c>&lt;…&gt;</c> and a
    /// <c>~name(…)</c> token taken out, then GAME-13's characters, then runs of spaces made one; null when nothing is
    /// left.
    /// </summary>
    public static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var plain = text.Replace(@"\n", " ", StringComparison.Ordinal);
        plain = Token().Replace(Tag().Replace(plain, " "), " ");
        plain = Spaces().Replace(UnsafeCharacters.Remove(plain), " ").Trim();
        return plain.Length == 0 ? null : plain;
    }

    /// <summary>
    /// <paramref name="text"/> cut to at most <see cref="GameText.LongestDescription"/> characters: after the last sentence's stop within
    /// them, else at the last space, else at the bound, with nothing added.
    /// </summary>
    public static string Cap(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length <= GameText.LongestDescription)
        {
            return text;
        }

        for (var i = GameText.LongestDescription - 1; i > 0; i--)
        {
            if (text[i] is '.' or '!' or '?' && char.IsWhiteSpace(text[i + 1]))
            {
                return text[..(i + 1)];
            }
        }

        var space = text.LastIndexOf(' ', GameText.LongestDescription);
        return (space > 0 ? text[..space] : text[..GameText.LongestDescription]).TrimEnd();
    }

    /// <summary>
    /// The description each place keeps, by its index in <paramref name="texts"/>: its cleaned and capped text, or null
    /// when it has none or the cleaned text is shared by <see cref="Shared"/> places or more.
    /// </summary>
    public static string?[] Keep(IReadOnlyList<string?> texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        var cleaned = texts.Select(Clean).ToArray();
        var counts = cleaned.OfType<string>().GroupBy(t => t, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        return [.. cleaned.Select(text => text is not null && counts[text] < Shared ? Cap(text) : null)];
    }

    [GeneratedRegex("<[^>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex Tag();

    [GeneratedRegex(@"~\w+\([^)]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex Token();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();
}
