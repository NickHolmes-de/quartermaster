using Quartermaster.Places;
using Quartermaster.Store.Queries;
using Quartermaster.Store.Sqlite;
using Quartermaster.Voice.Llm;

namespace Quartermaster.App;

/// <summary>
/// The places' functions <c>query</c> calls (ADR 0035, docs/crew-member-query.md "The Query"):
/// <list type="bullet">
/// <item><see cref="PlaceNamed"/>, <c>place_named(text)</c>: the charts' name of the place that best matches what was
/// said, by the store of places' own match (<see cref="PlaceIndex.Find"/>), or null. It gives a name from the store, so that
/// a column that is one call of it leaves as a name (ADR 0036).</item>
/// <item><see cref="DistanceKm"/>, <c>distance_km(a, b)</c>: the straight-line kilometres between two places, each
/// matched the same way, from their positions in <see cref="StoreTables.PlacePositions"/>, which no view reads; null
/// when either has no position or they are in different systems (docs/locations.md "Distances").</item>
/// </list>
/// Each name is matched through the store of places the app holds now, and the positions read through a read-only
/// connection of its own on the universe's database, so that the query's guarded connection never reads them. A match
/// is kept while the store of places is the same one, and the positions, read whole, until the universe's database is
/// written again, so that a query ordered by a distance over every place matches each name and reads the table once.
/// Not for use by two threads at once, as the query's connection isn't.
/// </summary>
internal sealed class PlaceFunctions : IDisposable
{
    /// <summary>The function that matches a place's name by the store of places' own match, misspellings included.</summary>
    public const string PlaceNamed = "place_named";

    /// <summary>The function that gives the straight-line distance between two places in one system.</summary>
    public const string DistanceKm = "distance_km";

    // The most names kept matched, so that a query can't grow the memory without bound; past it, the matches start again.
    private const int MostKept = 4096;

    private readonly Func<PlaceIndex?> _places;
    private readonly SqliteConnection _reader;
    private readonly SqliteStatement _positionsRead;
    private readonly SqliteStatement _version;

    // What was matched, for the store of places _keptFor; reset when it changes.
    private PlaceIndex? _keptFor;
    private readonly Dictionary<string, IReadOnlyList<Place>> _found = new(StringComparer.Ordinal);

    // Every position the table holds, by record, as of the database's _positionsVersion; null before the first read.
    private Dictionary<string, Position>? _positions;
    private long _positionsVersion;

    /// <param name="places">The store of places now; null for none, which matches nothing.</param>
    /// <param name="universe">The URI of the universe's database, which a connection of the writer's holds open.</param>
    /// <exception cref="SqliteException">The database can't be opened, or its table read.</exception>
    public PlaceFunctions(Func<PlaceIndex?> places, string universe)
    {
        ArgumentNullException.ThrowIfNull(places);
        _places = places;
        _reader = SqliteConnection.Open(universe, SqliteOpenOptions.ReadOnly | SqliteOpenOptions.Uri);
        try
        {
            // A position is by the place's number, and the place's record is in the places' table.
            _positionsRead = _reader.Prepare(
                $"SELECT p.record, q.x, q.y, q.z FROM {StoreTables.PlacePositions.Name} q JOIN {StoreTables.Places.Name} p ON p.number = q.place");
            _version = _reader.Prepare("PRAGMA data_version");
        }
        catch
        {
            _positionsRead?.Dispose();
            _reader.Dispose();
            throw;
        }

        All =
        [
            new(PlaceNamed, 1, arguments => Found(arguments[0])?.Name, GivesName: true),
            new(DistanceKm, 2, arguments => Distance(arguments[0], arguments[1])),
        ];
    }

    /// <summary>The functions over the universe's database among the store's <paramref name="databases"/>.</summary>
    /// <exception cref="SqliteException">The database can't be opened, or its table read.</exception>
    public static PlaceFunctions On(IReadOnlyList<(string Schema, string Uri)> databases, Func<PlaceIndex?> places)
    {
        ArgumentNullException.ThrowIfNull(databases);
        return new PlaceFunctions(places, databases.Single(d => d.Schema == StoreTables.Universe).Uri);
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
            || PositionOf(first) is not { } a || PositionOf(second) is not { } b)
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

    /// <summary>The place's position as the universe's table holds it, or null for none.</summary>
    private Position? PositionOf(Place place) => Positions().TryGetValue(place.Key, out var position) ? position : null;

    /// <summary>
    /// Every position the table holds, read whole again whenever another connection has written the universe's
    /// database since the last read (SQLite's <c>data_version</c>), so that a table written after the store of places
    /// changed is never read from an older copy.
    /// </summary>
    private Dictionary<string, Position> Positions()
    {
        var version = Step(_version, s => s.GetInt64(0));
        if (_positions is not null && version == _positionsVersion)
        {
            return _positions;
        }

        var positions = new Dictionary<string, Position>(StringComparer.Ordinal);
        _positionsRead.Reset();
        try
        {
            while (_positionsRead.Step())
            {
                if (_positionsRead.GetText(0) is { } record)
                {
                    positions[record] = new Position(_positionsRead.GetDouble(1), _positionsRead.GetDouble(2), _positionsRead.GetDouble(3));
                }
            }
        }
        finally
        {
            // Releases the read lock, so that a write of the universe never waits on it.
            _positionsRead.Reset();
        }

        (_positions, _positionsVersion) = (positions, version);
        return positions;
    }

    private static T Step<T>(SqliteStatement statement, Func<SqliteStatement, T> read)
    {
        statement.Reset();
        try
        {
            return statement.Step() ? read(statement) : default!;
        }
        finally
        {
            statement.Reset();
        }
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

    public void Dispose()
    {
        _version.Dispose();
        _positionsRead.Dispose();
        _reader.Dispose();
    }
}
