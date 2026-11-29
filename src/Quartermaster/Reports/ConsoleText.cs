using System.Buffers;

namespace Quartermaster.Reports;

/// <summary>
/// Cleans text from the game before the console prints it (GAME-13). A location, a contract's title or a faction can
/// be chosen by other players, so it must not be able to move the cursor, rewrite the screen, set the clipboard,
/// or hide or reorder what is shown.
/// </summary>
internal static class ConsoleText
{
    /// <summary>What an unsafe character is replaced with.</summary>
    public const char Replacement = '?';

    /// <summary>
    /// Every character <see cref="Clean"/> replaces, by code point so that none sits invisibly in this file: the
    /// control characters (Unicode category Cc, the escape character and the C1 controls among them), the line and
    /// paragraph separators, the bidirectional controls, and the invisible format characters that can hide or
    /// reorder text.
    /// </summary>
    private static readonly SearchValues<char> Unsafe = SearchValues.Create(Ranges(
        (0x0000, 0x001F), // C0 controls
        (0x007F, 0x009F), // DEL and the C1 controls
        (0x061C, 0x061C), // Arabic letter mark
        (0x200B, 0x200F), // zero-width space, non-joiner and joiner; left-to-right and right-to-left marks
        (0x2028, 0x2029), // line and paragraph separators
        (0x202A, 0x202E), // bidirectional embeddings and overrides
        (0x2060, 0x2064), // word joiner and the invisible operators
        (0x2066, 0x2069), // bidirectional isolates
        (0xFFF9, 0xFFFB))); // interlinear annotation controls

    /// <summary>
    /// The text with every unsafe character replaced by <see cref="Replacement"/>. Text with none is returned as it
    /// is, so that the common case builds no new string.
    /// </summary>
    public static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var first = text.AsSpan().IndexOfAny(Unsafe);
        if (first < 0)
        {
            return text;
        }

        return string.Create(text.Length, (text, first), static (clean, state) =>
        {
            state.text.AsSpan().CopyTo(clean);
            var rest = clean[state.first..];
            int next;
            while ((next = rest.IndexOfAny(Unsafe)) >= 0)
            {
                rest[next] = Replacement;
                rest = rest[(next + 1)..];
            }
        });
    }

    private static string Ranges(params (int From, int To)[] ranges)
    {
        var characters = new List<char>();
        foreach (var (from, to) in ranges)
        {
            for (var code = from; code <= to; code++)
            {
                characters.Add((char)code);
            }
        }

        return new string([.. characters]);
    }
}
