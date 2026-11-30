using System.Globalization;
using System.Text;

namespace Quartermaster.Places;

/// <summary>
/// Finding a place by the name the player said (docs/locations.md "Finding a Place by Name", #169): both sides
/// normalised alike, then matched in steps, an exact name, then every word given, then a bounded edit distance.
/// </summary>
internal static class PlaceNames
{
    /// <summary>
    /// The longest name that is matched; a longer one matches nothing.
    /// </summary>
    public const int MaxLength = 64;

    private static readonly Dictionary<string, string> Numerals = new(StringComparer.Ordinal)
    {
        ["i"] = "1", ["ii"] = "2", ["iii"] = "3", ["iv"] = "4", ["v"] = "5",
        ["vi"] = "6", ["vii"] = "7", ["viii"] = "8", ["ix"] = "9", ["x"] = "10",
        ["xi"] = "11", ["xii"] = "12", ["xiii"] = "13", ["xiv"] = "14", ["xv"] = "15",
        ["xvi"] = "16", ["xvii"] = "17", ["xviii"] = "18", ["xix"] = "19", ["xx"] = "20",
    };

    /// <summary>
    /// <paramref name="name"/> in lower case, without accents or apostrophes, with other punctuation as spaces, one
    /// space between words, and Roman numerals as digits: "Shepherd's Rest" is "shepherds rest", "Pyro III" is "pyro 3".
    /// </summary>
    public static string Normalise(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var text = new StringBuilder(name.Length);
        foreach (var c in name.Normalize(NormalizationForm.FormD))
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.NonSpacingMark || c is '\'' or '’' or '‘' or '`')
            {
                continue;
            }

            text.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }

        var words = text.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Select(word => Numerals.GetValueOrDefault(word, word)));
    }

    /// <summary>
    /// The places whose names match <paramref name="said"/>, at most <paramref name="limit"/>, the closest first:
    /// from the first step that finds any of an exact name, names that hold every word given, and names within an
    /// edit distance of a fifth of their length. Within a step, the places the starmap shows come before hidden ones, so that the name of a place the player can see wins.
    /// </summary>
    public static IReadOnlyList<Place> Match(IEnumerable<(Place Place, string Normalised)> places, string said, int limit)
    {
        ArgumentNullException.ThrowIfNull(said);
        if (said.Length > MaxLength)
        {
            return [];
        }

        var wanted = Normalise(said);
        if (wanted.Length == 0)
        {
            return [];
        }

        var candidates = places.ToList();
        var exact = candidates.Where(c => c.Normalised == wanted).Select(c => (c.Place, Score: 0));
        var words = wanted.Split(' ');
        var allWords = candidates
            .Where(c => words.All(word => c.Normalised.Split(' ').Contains(word, StringComparer.Ordinal)))
            .Select(c => (c.Place, Score: c.Normalised.Length - wanted.Length));
        var close = candidates
            .Select(c => (c.Place, Score: Distance(wanted, c.Normalised, c.Normalised.Length / 5)))
            .Where(c => c.Score >= 0);

        foreach (var step in new[] { exact, allWords, close })
        {
            var found = step
                .OrderBy(c => c.Place.Shown ? 0 : 1)
                .ThenBy(c => c.Score)
                .ThenBy(c => c.Place.Name, StringComparer.Ordinal)
                .Take(limit)
                .Select(c => c.Place)
                .ToList();
            if (found.Count > 0)
            {
                return found;
            }
        }

        return [];
    }

    /// <summary>
    /// The Damerau-Levenshtein distance (optimal string alignment) between <paramref name="a"/> and
    /// <paramref name="b"/>, or -1 when it is more than <paramref name="limit"/>.
    /// </summary>
    public static int Distance(string a, string b, int limit)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (Math.Abs(a.Length - b.Length) > limit)
        {
            return -1;
        }

        var previous2 = new int[b.Length + 1];
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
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

            (previous2, previous, current) = (previous, current, previous2);
        }

        return previous[b.Length] <= limit ? previous[b.Length] : -1;
    }
}
