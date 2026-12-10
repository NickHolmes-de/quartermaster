using Mags.Places;
using Mags.Store.Queries;
using Mags.Voice.Llm;

namespace Mags.App;

/// <summary>
/// The places' functions <c>query</c> calls (docs/voice-llm-views.md "The Places' Views and Functions", docs/crew-member-query.md "The Query"):
/// <list type="bullet">
/// <item><see cref="PlaceNamed"/>, <c>place_named(text)</c>: the charts' name of the place that best matches what was
/// said, by the store of places' own match (<see cref="PlaceIndex.Find"/>), or null. It gives a name from the store, so that
/// a column that is one call of it leaves as a name.</item>
/// <item><see cref="DistanceKm"/>, <c>distance_km(a, b)</c>: the straight-line kilometres between two places, each
/// matched the same way, from their positions in the store of places, built from the same universe's file in the same
/// read as <see cref="StoreTables.PlacePositions"/>, which no view reads; null when either has no position or they are
/// in different systems (docs/locations.md "Distances").</item>
/// </list>
/// Each name is matched, and its position taken, through the store of places the app holds now, so that the query's
/// guarded connection never reads a position. A match is kept while the store of places is the same one, so that a
/// query ordered by a distance over every place matches each name once. Not for use by two threads at once, as the
/// query's connection isn't.
/// </summary>
internal sealed class PlaceFunctions
{
    /// <summary>The function that matches a place's name by the store of places' own match, misspellings included.</summary>
    public const string PlaceNamed = "place_named";

    /// <summary>The function that gives the straight-line distance between two places in one system.</summary>
    public const string DistanceKm = "distance_km";

    // The most names kept matched, so that a query can't grow the memory without bound; past it, the matches start again.
    private const int MostKept = 4096;

    private readonly Func<PlaceIndex?> _places;

    // What was matched, for the store of places _keptFor; reset when it changes.
    private PlaceIndex? _keptFor;
    private readonly Dictionary<string, IReadOnlyList<Place>> _found = new(StringComparer.Ordinal);

    /// <param name="places">The store of places now; null for none, which matches nothing.</param>
    public PlaceFunctions(Func<PlaceIndex?> places)
    {
        ArgumentNullException.ThrowIfNull(places);
        _places = places;
        All =
        [
            new(PlaceNamed, 1, arguments => Found(arguments[0])?.Name, GivesName: true),
            new(DistanceKm, 2, arguments => Distance(arguments[0], arguments[1])),
        ];
    }

    /// <summary>The functions, to register on the query's connection.</summary>
    public IReadOnlyList<QueryFunction> All { get; }

    /// <summary>The place that best matches what was said, or null for no text, no store of places, or no match.</summary>
    private Place? Found(object? said) => Matches(said) is [var best, ..] ? best : null;

    /// <summary>Every place that matches what was said, the best first; none for no text, no store of places, or no match.</summary>
    private IReadOnlyList<Place> Matches(object? said)
    {
        if (said is not string { Length: > 0 } text || Current() is not { } places)
        {
            return [];
        }

        if (_found.TryGetValue(text, out var kept))
        {
            return kept;
        }

        if (_found.Count >= MostKept)
        {
            _found.Clear();
        }

        var found = places.Find(text);
        _found[text] = found;
        return found;
    }

    /// <summary>
    /// The kilometres between the two places said, or null. Each name's best match is taken; where the two are in
    /// different systems, the first pair of their matches in one system is, so that "Nyx Gateway" means the one beside
    /// the other place (docs/locations.md "Finding a Place by Name").
    /// </summary>
    private object? Distance(object? from, object? to)
    {
        var (froms, tos) = (Matches(from), Matches(to));
        if (_keptFor is not { } places || InOneSystem(places, froms, tos) is not (var first, var second)
            || first.Position is not { } a || second.Position is not { } b)
        {
            return null;
        }

        return a.DistanceTo(b) / 1000;
    }

    /// <summary>The first pair of the two names' matches, the best first, that are in one system; null for none.</summary>
    private static (Place, Place)? InOneSystem(PlaceIndex places, IReadOnlyList<Place> froms, IReadOnlyList<Place> tos)
    {
        foreach (var first in froms)
        {
            if (places.SystemOf(first) is not { } system)
            {
                continue;
            }

            foreach (var second in tos)
            {
                if (places.SystemOf(second) == system)
                {
                    return (first, second);
                }
            }
        }

        return null;
    }

    /// <summary>The store of places now, with the matches kept for another dropped.</summary>
    private PlaceIndex? Current()
    {
        var places = _places();
        if (!ReferenceEquals(places, _keptFor))
        {
            _found.Clear();
            _keptFor = places;
        }

        return places;
    }
}
