using System.Buffers;

namespace Mags.Protocol.Text;

/// <summary>
/// The characters GAME-13 names, which text from the game must not carry into what the app shows or says: a location,
/// a contract's title or a faction can be chosen by other players, so it must not be able to move the cursor, rewrite
/// the screen, set the clipboard, or hide or reorder what is shown. The console report and the overlay replace them
/// (GAME-13, GAME-22), and the voice takes them out (docs/voice-debriefs.md "Text From the Game Spoken"). It is in the
/// shared protocol's project, so that both executables clean through one function (docs/overlay.md "The Panels").
/// </summary>
public static class UnsafeCharacters
{
    /// <summary>
    /// Every character GAME-13 names, by code point so that none sits invisibly in this file: the control characters
    /// (Unicode category Cc, the escape character and the C1 controls among them), the line and paragraph separators,
    /// the bidirectional controls, and the invisible format characters that can hide or reorder text.
    /// </summary>
    public static SearchValues<char> All { get; } = SearchValues.Create(Ranges(
        (0x0000, 0x001F), // C0 controls
        (0x007F, 0x009F), // DEL and the C1 controls
        (0x061C, 0x061C), // Arabic letter mark
        (0x200B, 0x200F), // zero-width space, non-joiner and joiner; left-to-right and right-to-left marks
        (0x2028, 0x2029), // line and paragraph separators
        (0x202A, 0x202E), // bidirectional embeddings and overrides
        (0x2060, 0x2064), // word joiner and the invisible operators
        (0x2066, 0x2069), // bidirectional isolates
        (0xFFF9, 0xFFFB))); // interlinear annotation controls

    /// <summary>What <see cref="Replace"/> puts in place of each character of <see cref="All"/>.</summary>
    public const char Replacement = '?';

    /// <summary>
    /// The text with every character of <see cref="All"/> replaced by <see cref="Replacement"/>, so that what was taken
    /// out still shows; text with none is returned as it is, so that the common case builds no new string.
    /// </summary>
    public static string Replace(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var first = text.AsSpan().IndexOfAny(All);
        if (first < 0)
        {
            return text;
        }

        return string.Create(text.Length, (text, first), static (clean, state) =>
        {
            state.text.AsSpan().CopyTo(clean);
            var rest = clean[state.first..];
            int next;
            while ((next = rest.IndexOfAny(All)) >= 0)
            {
                rest[next] = Replacement;
                rest = rest[(next + 1)..];
            }
        });
    }

    /// <summary>The text with every character of <see cref="All"/> taken out; text with none is returned as it is.</summary>
    public static string Remove(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        return text.AsSpan().IndexOfAny(All) < 0 ? text : Without(text);
    }

    /// <summary>The text with every character of <see cref="All"/> taken out, made a string once.</summary>
    public static string Remove(ReadOnlySpan<char> text) => text.IndexOfAny(All) < 0 ? new string(text) : Without(text);

    /// <summary>The runs of text between the characters of <see cref="All"/>, copied into one string.</summary>
    private static string Without(ReadOnlySpan<char> text)
    {
        var removed = 0;
        for (var rest = text; rest.IndexOfAny(All) is var at and >= 0; rest = rest[(at + 1)..])
        {
            removed++;
        }

        return string.Create(text.Length - removed, text, static (kept, rest) =>
        {
            while (rest.IndexOfAny(All) is var at and >= 0)
            {
                rest[..at].CopyTo(kept);
                kept = kept[at..];
                rest = rest[(at + 1)..];
            }

            rest.CopyTo(kept);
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
