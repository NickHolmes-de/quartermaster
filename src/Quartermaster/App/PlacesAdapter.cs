using Quartermaster.Places;
using Quartermaster.Text;
using Quartermaster.Voice.Llm;

namespace Quartermaster.App;

/// <summary>
/// Maps the store of places to the <c>universe</c> tables of places, their services, positions and entity names (ADR
/// 0026), and those tables back to a store of places (docs/universe-store.md "The Places in It"): one mapping each way,
/// which the extraction's command writes into the universe's file (<see cref="UniverseFile"/>), the app into the crew
/// member's store, and <c>measure-llm</c> into its made-up store. <c>query</c>'s <c>place_named</c> matches against the
/// store of places itself, and its <c>distance_km</c> reads the positions (<see cref="PlaceFunctions"/>).
/// </summary>
internal static class PlacesAdapter
{
    /// <summary>The places' tables, the ones <see cref="Store"/> reads.</summary>
    public static IReadOnlyList<StoreTable> Tables { get; } =
        [StoreTables.Places, StoreTables.PlaceServices, StoreTables.PlacePositions, StoreTables.PlaceEntities];

    /// <summary>The tables' rows for the store of places, each place numbered in the store's order.</summary>
    /// <param name="places">The store of places; null for none, which leaves the tables empty.</param>
    public static StoreRows Rows(PlaceIndex? places)
    {
        var rows = new StoreRows(StoreTables.Universe);
        if (places is null)
        {
            return rows;
        }

        // Each place numbered in the store's order, so that a place's parent is a number in the same table.
        var numbers = new Dictionary<string, long>(StringComparer.Ordinal);
        var kept = new List<Place>();
        foreach (var place in places.Store.Places)
        {
            if (numbers.TryAdd(place.Key, numbers.Count + 1L))
            {
                kept.Add(place);
            }
        }

        foreach (var place in kept)
        {
            var number = numbers[place.Key];
            rows.Add(StoreTables.Places,
                number,
                place.Key,
                place.Name,
                place.Kind.ToolKind,
                place.Parent is { } parent && numbers.TryGetValue(parent, out var on) ? on : null,
                places.BodyOf(place)?.Name,
                places.SystemOf(place)?.Name,
                place.Shown ? StoreTables.Yes : StoreTables.No,
                Description(place));
            // Only the services the app knows, so that a key a store of places holds beyond them never reaches a query (DATA-17).
            foreach (var service in place.Services.Where(s => Services.All.Contains(s, StringComparer.Ordinal)))
            {
                rows.Add(StoreTables.PlaceServices, number, service);
            }

            if (place.Position is { } position)
            {
                rows.Add(StoreTables.PlacePositions, number, position.X, position.Y, position.Z);
            }

            foreach (var entity in place.EntityNames)
            {
                rows.Add(StoreTables.PlaceEntities, number, entity);
            }
        }

        return rows;
    }

    /// <summary>
    /// The store of places the tables' <paramref name="rows"/> hold, with <paramref name="header"/>'s build: the places
    /// in their numbers' order, each with its parent, position, services and entity names. A place written by
    /// <see cref="Rows"/> and read back is the place, but for what the tables leave out on purpose: a service the app
    /// doesn't know, a parent the store lacks, and each sentence of a description that holds a digit.
    /// </summary>
    /// <exception cref="InvalidDataException">A row's value is not of its column's kind, or a key is held twice.</exception>
    public static PlaceStore Store(UniverseHeader header, StoreRows rows)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(rows);
        var records = new Dictionary<long, string>();
        foreach (var row in rows.Of(StoreTables.Places))
        {
            if (!records.TryAdd(Number(row[0]), Text(row[1])))
            {
                throw new InvalidDataException("A place's number held twice");
            }
        }

        var services = Grouped(rows.Of(StoreTables.PlaceServices));
        var entities = Grouped(rows.Of(StoreTables.PlaceEntities));
        var positions = new Dictionary<long, Position>();
        foreach (var row in rows.Of(StoreTables.PlacePositions))
        {
            if (!positions.TryAdd(Number(row[0]), new Position(Real(row[1]), Real(row[2]), Real(row[3]))))
            {
                throw new InvalidDataException("A place's position held twice");
            }
        }

        var keys = new HashSet<string>(StringComparer.Ordinal);
        var places = new List<Place>();
        foreach (var row in rows.Of(StoreTables.Places).OrderBy(r => Number(r[0])))
        {
            var number = Number(row[0]);
            var key = Text(row[1]);
            if (!keys.Add(key))
            {
                throw new InvalidDataException("A place's record held twice");
            }

            places.Add(new Place(
                key,
                Text(row[2]),
                PlaceKindNames.FromToolKind(Text(row[3])),
                row[4] is null ? null : records.GetValueOrDefault(Number(row[4])),
                Text(row[7]) == StoreTables.Yes,
                positions.TryGetValue(number, out var position) ? position : null,
                services.GetValueOrDefault(number) ?? [],
                entities.GetValueOrDefault(number) ?? [],
                row[8] is null ? null : Text(row[8])));
        }

        return new PlaceStore(header.Channel, header.Branch, header.Version, header.Build, header.BuiltAt, places);
    }

    private static Dictionary<long, List<string>> Grouped(IReadOnlyList<object?[]> rows)
    {
        var grouped = new Dictionary<long, List<string>>();
        foreach (var row in rows)
        {
            var number = Number(row[0]);
            if (!grouped.TryGetValue(number, out var values))
            {
                grouped.Add(number, values = []);
            }

            values.Add(Text(row[1]));
        }

        return grouped;
    }

    private static long Number(object? value) => value as long? ?? throw new InvalidDataException("A place's number that is not a whole number");

    private static double Real(object? value) => value switch
    {
        double real => real,
        long whole => whole,
        _ => throw new InvalidDataException("A position that is not a number"),
    };

    private static string Text(object? value) => value as string ?? throw new InvalidDataException("A place's text that is not text");

    /// <summary>
    /// A place's description as the <c>places</c> view holds it: cleaned of GAME-13's characters again and cut at
    /// <see cref="GameText.LongestDescription"/> characters, though the store keeps it so, since a store is a file any
    /// program could have written; then without each sentence that holds a digit, so that the answer has no figure from
    /// it to say, which the prompt alone did not stop (#326). Null when nothing is left.
    /// </summary>
    internal static string? Description(Place place)
    {
        if (place.Description is not { } text)
        {
            return null;
        }

        var kept = Sentence.Split(GameText.Clean(text, GameText.LongestDescription)).Where(s => !s.Any(char.IsAsciiDigit));
        var sent = string.Join(" ", kept);
        return sent.Length == 0 ? null : sent;
    }
}
