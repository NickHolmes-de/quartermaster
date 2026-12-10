using System.Buffers;
using System.Globalization;
using System.Text.RegularExpressions;
using Mags.Protocol.Text;
using Mags.Text;

namespace Mags.Voice.Speaking;

/// <summary>
/// Text made ready for the voice (docs/voice-debriefs.md "Text From the Game Spoken" and docs/voice-speaking.md "The Speaking Voice"): the characters GAME-13
/// names taken out, every figure written in words, and nothing left but words and the punctuation that ends or splits a
/// sentence, so that the voice reads plain text and nothing can change how it is spoken (CLOUD-11).
/// </summary>
public static partial class SpokenText
{
    /// <summary>A maker's code at the start of a ship's class: four capitals and an underscore, as in <c>DRAK_</c>.</summary>
    [GeneratedRegex("^[A-Z]{4}_", RegexOptions.CultureInvariant)]
    private static partial Regex MakerCode();

    /// <summary>
    /// A name from the game, as it may be spoken or sent: cleaned of GAME-13's characters, and cut at
    /// <see cref="GameText.LongestName"/> characters.
    /// </summary>
    public static string Name(string? fromGame) => GameText.Clean(fromGame, GameText.LongestName);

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
    /// The text as the voice takes it: GAME-13's characters out, dates and months in words, then figures in words, an
    /// ampersand as "and", hyphens and
    /// every other sign as a space, and runs of spaces made one. Letters, apostrophes and the punctuation
    /// <c>. , ! ? ; :</c> are kept.
    /// </summary>
    public static string ForVoice(string? text)
    {
        var words = NumberWords.Write(Dates(UnsafeCharacters.Remove(text)));

        // One pass into one buffer: a space only between two words, so that runs of spaces are one and none starts or
        // ends the text, and none before a sign, so that a sign set apart from its word by the replacements above is
        // joined to it again: "hundred ." is "hundred.". An ampersand is " and ", so the buffer may need more room.
        var most = words.Length + (2 * words.AsSpan().Count('&'));
        char[]? rented = null;
        Span<char> kept = most <= 512 ? stackalloc char[most] : (rented = ArrayPool<char>.Shared.Rent(most));
        try
        {
            var length = 0;
            var space = false;
            foreach (var character in words)
            {
                if (char.IsLetter(character) || character == '\'')
                {
                    if (space && length > 0)
                    {
                        kept[length++] = ' ';
                    }

                    space = false;
                    kept[length++] = character;
                }
                else if (character is '.' or ',' or '!' or '?' or ';' or ':')
                {
                    space = false;
                    kept[length++] = character;
                }
                else if (character == '&')
                {
                    if (length > 0)
                    {
                        kept[length++] = ' ';
                    }

                    "and".CopyTo(kept[length..]);
                    length += 3;
                    space = true;
                }
                else
                {
                    space = true;
                }
            }

            return new string(kept[..length]);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    private static readonly string[] MonthNames =
    [
        "January", "February", "March", "April", "May", "June",
        "July", "August", "September", "October", "November", "December",
    ];

    /// <summary>
    /// A date as the tools give it, <c>YYYY-MM-DD</c>, or a month, <c>YYYY-MM</c>, standing alone: no digit or hyphen
    /// just before it, and no digit or hyphenated digit just after it. Only 0 to 9 are digits here, since <c>\d</c>
    /// matches every Unicode digit, which <c>int.Parse</c> can't read.
    /// </summary>
    [GeneratedRegex(@"(?<![0-9-])(?<year>[0-9]{4})-(?<month>[0-9]{2})(?:-(?<day>[0-9]{2}))?(?![0-9]|-[0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex DateOrMonth();

    /// <summary>
    /// Each real date or month in the text written in words, in British order and with its year, so that
    /// <c>2026-11-28</c> is "the twenty eighth of November two thousand and twenty six" and <c>2026-11</c> "November
    /// two thousand and twenty six". One that is no real date (<c>2026-13-01</c>, <c>2026-02-30</c>) is left as it is.
    /// </summary>
    private static string Dates(string text) =>
        DateOrMonth().Replace(text, match =>
        {
            var year = int.Parse(match.Groups["year"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
            var month = int.Parse(match.Groups["month"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
            if (year < 1 || month is < 1 or > 12)
            {
                return match.Value;
            }

            var monthAndYear = $"{MonthNames[month - 1]} {NumberWords.Whole(year)}";
            if (!match.Groups["day"].Success)
            {
                return monthAndYear;
            }

            var day = int.Parse(match.Groups["day"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
            return day < 1 || day > DateTime.DaysInMonth(year, month)
                ? match.Value
                : $"the {NumberWords.Ordinal(NumberWords.Whole(day))} of {monthAndYear}";
        });

    /// <summary>The sentences of text made ready by <see cref="ForVoice"/>, each with its stop, empty ones left out (<see cref="Sentence.Split"/>).</summary>
    public static IReadOnlyList<string> Sentences(string text) => Sentence.Split(text);
}
