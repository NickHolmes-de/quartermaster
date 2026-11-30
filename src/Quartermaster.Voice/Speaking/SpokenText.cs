using System.Text;
using System.Text.RegularExpressions;
using Quartermaster.Text;

namespace Quartermaster.Voice.Speaking;

/// <summary>
/// Text made ready for the voice (docs/voice.md "Text From the Game Spoken", ADR 0015): the characters GAME-13 names
/// taken out, every figure written in words, and nothing left but words and the punctuation that ends or splits a
/// sentence, so that the voice reads plain text and nothing can change how it is spoken (CLOUD-11).
/// </summary>
public static partial class SpokenText
{
    /// <summary>The longest text from the game that is spoken; a longer one is cut there.</summary>
    public const int LongestName = 64;

    /// <summary>A maker's code at the start of a ship's class: four capitals and an underscore, as in <c>DRAK_</c>.</summary>
    [GeneratedRegex("^[A-Z]{4}_", RegexOptions.CultureInvariant)]
    private static partial Regex MakerCode();

    /// <summary>A sentence's end: its stop, and the spaces after it.</summary>
    [GeneratedRegex(@"(?<=[.!?])\s+", RegexOptions.CultureInvariant)]
    private static partial Regex SentenceEnd();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();

    /// <summary>A name from the game, as it may be spoken: cleaned of GAME-13's characters, and cut at 64 characters.</summary>
    public static string Name(string? fromGame)
    {
        var clean = UnsafeCharacters.Remove(fromGame).Trim();
        return clean.Length > LongestName ? clean[..LongestName] : clean;
    }

    /// <summary>
    /// A ship's class spoken as a name: its underscores made spaces, and a leading maker's code of four capitals
    /// dropped, so that <c>DRAK_Cutlass_Black</c> is "Cutlass Black". A class with no such code is spoken as it is,
    /// cleaned.
    /// </summary>
    public static string ShipName(string? shipClass)
    {
        var name = Name(shipClass);
        return MakerCode().Replace(name, string.Empty).Replace('_', ' ').Trim();
    }

    /// <summary>
    /// The text as the voice takes it: GAME-13's characters out, figures in words, an ampersand as "and", hyphens and
    /// every other sign as a space, and runs of spaces made one. Letters, apostrophes and the punctuation
    /// <c>. , ! ? ; :</c> are kept.
    /// </summary>
    public static string ForVoice(string? text)
    {
        var words = NumberWords.Write(UnsafeCharacters.Remove(text));
        var kept = new StringBuilder(words.Length);
        foreach (var character in words)
        {
            if (char.IsLetter(character) || character is '\'' or '.' or ',' or '!' or '?' or ';' or ':')
            {
                kept.Append(character);
            }
            else if (character == '&')
            {
                kept.Append(" and ");
            }
            else
            {
                kept.Append(' ');
            }
        }

        // A sign set apart from its word by the replacements above is joined to it again: "hundred ." is "hundred.".
        var joined = Spaces().Replace(kept.ToString(), " ").Trim();
        return PunctuationAfterSpace().Replace(joined, "$1");
    }

    [GeneratedRegex(@" ([.,!?;:])", RegexOptions.CultureInvariant)]
    private static partial Regex PunctuationAfterSpace();

    /// <summary>The sentences of text made ready by <see cref="ForVoice"/>, each with its stop, empty ones left out.</summary>
    public static IReadOnlyList<string> Sentences(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return [.. SentenceEnd().Split(text).Select(s => s.Trim()).Where(s => s.Length > 0)];
    }
}
