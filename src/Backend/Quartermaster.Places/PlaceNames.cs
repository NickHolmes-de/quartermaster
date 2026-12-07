using System.Buffers;
using System.Globalization;
using System.Text;
using Quartermaster.Text;

namespace Quartermaster.Places;

/// <summary>A place with its name as <see cref="PlaceNames.Normalise"/> gives it, split into its words once, when the index is built.</summary>
internal sealed record NamedPlace(Place Place, string Normalised, string[] Words)
{
    public static NamedPlace Of(Place place)
    {
        var normalised = PlaceNames.Normalise(place.Name);
        return new(place, normalised, normalised.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}

/// <summary>
/// Finding a place by the name the player said (docs/locations.md "Finding a Place by Name", #169): both sides
/// normalised alike, then matched in steps, an exact name, then every word given, then a bounded edit distance.
/// </summary>
internal static class PlaceNames
{
    private static readonly Dictionary<string, string> Numerals = new(StringComparer.Ordinal)
    {
        ["i"] = "1", ["ii"] = "2", ["iii"] = "3", ["iv"] = "4", ["v"] = "5",
        ["vi"] = "6", ["vii"] = "7", ["viii"] = "8", ["ix"] = "9", ["x"] = "10",
        ["xi"] = "11", ["xii"] = "12", ["xiii"] = "13", ["xiv"] = "14", ["xv"] = "15",
        ["xvi"] = "16", ["xvii"] = "17", ["xviii"] = "18", ["xix"] = "19", ["xx"] = "20",
    };

    private static readonly Dictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> NumeralOf =
        Numerals.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>The characters a name is worked on in the stack; a longer one rents its buffers.</summary>
    private const int OnStack = 256;

    /// <summary>
    /// <paramref name="name"/> in lower case, without accents or apostrophes, with other punctuation as spaces, one
    /// space between words, and Roman numerals as digits: "Shepherd's Rest" is "shepherds rest", "Pyro III" is "pyro 3".
    /// One pass over the decomposed name into one buffer, so that only the result is a string.
    /// </summary>
    public static string Normalise(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var length = name.AsSpan().GetNormalizedLength(NormalizationForm.FormD);

        // A word can grow by one character ("x" is "10"), and every word has a separator or the start before it.
        var room = 2 * length;
        char[]? rentedDecomposed = null;
        char[]? rentedText = null;
        try
        {
            var decomposed = length <= OnStack ? stackalloc char[OnStack] : (rentedDecomposed = ArrayPool<char>.Shared.Rent(length));
            var text = room <= 2 * OnStack ? stackalloc char[2 * OnStack] : (rentedText = ArrayPool<char>.Shared.Rent(room));
            name.AsSpan().TryNormalize(decomposed, out var written, NormalizationForm.FormD);

            var count = 0;
            var wordStart = -1;
            foreach (var c in decomposed[..written])
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c is '\'' or '’' or '‘' or '`')
                {
                    continue;
                }

                if (char.IsLetterOrDigit(c))
                {
                    if (wordStart < 0)
                    {
                        if (count > 0)
                        {
                            text[count++] = ' ';
                        }

                        wordStart = count;
                    }

                    text[count++] = char.ToLowerInvariant(c);
                }
                else if (wordStart >= 0)
                {
                    count = EndWord(text, wordStart, count);
                    wordStart = -1;
                }
            }

            if (wordStart >= 0)
            {
                count = EndWord(text, wordStart, count);
            }

            return new string(text[..count]);
        }
        finally
        {
            if (rentedDecomposed is not null)
            {
                ArrayPool<char>.Shared.Return(rentedDecomposed);
            }

            if (rentedText is not null)
            {
                ArrayPool<char>.Shared.Return(rentedText);
            }
        }
    }

    /// <summary>Ends the word from <paramref name="start"/> to <paramref name="end"/>, a Roman numeral as its digits, and gives the new end.</summary>
    private static int EndWord(Span<char> text, int start, int end)
    {
        if (!NumeralOf.TryGetValue(text[start..end], out var digits))
        {
            return end;
        }

        digits.CopyTo(text[start..]);
        return start + digits.Length;
    }

    /// <summary>
    /// The places whose names match <paramref name="said"/>, the closest first:
    /// from the first step that finds any of an exact name, names that hold every word given, and names within an
    /// edit distance of a fifth of their length. Within a step, the places the starmap shows come before hidden ones, so that the name of a place the player can see wins.
    /// </summary>
    public static IReadOnlyList<Place> Match(IReadOnlyList<NamedPlace> places, string said)
    {
        ArgumentNullException.ThrowIfNull(places);
        ArgumentNullException.ThrowIfNull(said);
        if (said.Length > GameText.LongestName)
        {
            return [];
        }

        var wanted = Normalise(said);
        if (wanted.Length == 0)
        {
            return [];
        }

        var exact = places.Where(c => c.Normalised == wanted).Select(c => (c.Place, Score: 0));
        var allWords = places
            .Where(c => HoldsEvery(c.Words, wanted))
            .Select(c => (c.Place, Score: c.Normalised.Length - wanted.Length));
        var close = places
            .Select(c => (c.Place, Score: Distance(wanted, c.Normalised, c.Normalised.Length / 5)))
            .Where(c => c.Score >= 0);

        foreach (var step in new[] { exact, allWords, close })
        {
            var found = step
                .OrderBy(c => c.Place.Shown ? 0 : 1)
                .ThenBy(c => c.Score)
                .ThenBy(c => c.Place.Name, StringComparer.Ordinal)
                .Select(c => c.Place)
                .ToList();
            if (found.Count > 0)
            {
                return found;
            }
        }

        return [];
    }

    /// <summary>Whether <paramref name="words"/> holds every word of <paramref name="wanted"/>, which has one space between words.</summary>
    private static bool HoldsEvery(string[] words, string wanted)
    {
        foreach (var range in wanted.AsSpan().Split(' '))
        {
            var word = wanted.AsSpan(range);
            var held = false;
            foreach (var candidate in words)
            {
                if (word.SequenceEqual(candidate))
                {
                    held = true;
                    break;
                }
            }

            if (!held)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The cells of the three rows <see cref="Distance"/> works in the stack; a longer name rents them.</summary>
    private const int RowsOnStack = 768;

    /// <summary>
    /// The Damerau-Levenshtein distance (optimal string alignment) between <paramref name="a"/> and
    /// <paramref name="b"/>, or -1 when it is more than <paramref name="limit"/>.
    /// </summary>
    public static int Distance(ReadOnlySpan<char> a, ReadOnlySpan<char> b, int limit)
    {
        if (Math.Abs(a.Length - b.Length) > limit)
        {
            return -1;
        }

        var width = b.Length + 1;
        int[]? rented = null;
        try
        {
            var rows = 3 * width <= RowsOnStack ? stackalloc int[RowsOnStack] : (rented = ArrayPool<int>.Shared.Rent(3 * width));

            // Three rows in one buffer, turned by their offsets: the one before last, the last, and the current.
            var previous2At = 0;
            var previousAt = width;
            var currentAt = 2 * width;
            for (var j = 0; j <= b.Length; j++)
            {
                rows[previousAt + j] = j;
            }

            for (var i = 1; i <= a.Length; i++)
            {
                var previous2 = rows.Slice(previous2At, width);
                var previous = rows.Slice(previousAt, width);
                var current = rows.Slice(currentAt, width);
                current[0] = i;
                var rowMinimum = current[0];
                for (var j = 1; j <= b.Length; j++)
                {
                    var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    var value = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), previous[j - 1] + cost);
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    {
                        value = Math.Min(value, previous2[j - 2] + 1);
                    }

                    current[j] = value;
                    rowMinimum = Math.Min(rowMinimum, value);
                }

                if (rowMinimum > limit)
                {
                    return -1;
                }

                (previous2At, previousAt, currentAt) = (previousAt, currentAt, previous2At);
            }

            var distance = rows[previousAt + b.Length];
            return distance <= limit ? distance : -1;
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<int>.Shared.Return(rented);
            }
        }
    }
}
