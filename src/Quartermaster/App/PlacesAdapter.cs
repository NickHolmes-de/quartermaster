using Quartermaster.Places;
using Quartermaster.Voice.Llm;

namespace Quartermaster.App;

/// <summary>
/// Maps the store of places, as the app loads it today (docs/locations.md "The Store"), into the store's
/// <c>universe</c> tables of places, their services and their positions (ADR 0026), as a step until the milestone The
/// Universe has the extraction write the universe's database. The place tools still read the store of places itself;
/// <c>query</c>'s <c>distance_km</c> reads the positions (<see cref="PlaceFunctions"/>).
/// </summary>
internal static class PlacesAdapter
{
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
                place.Name,
                place.Kind.ToolKind,
                place.Parent is { } parent && numbers.TryGetValue(parent, out var on) ? on : null,
                places.BodyOf(place)?.Name,
                places.SystemOf(place)?.Name,
                PlaceQueries.Description(place));
            foreach (var service in place.Services)
            {
                rows.Add(StoreTables.PlaceServices, number, service);
            }

            if (place.Position is { } position)
            {
                rows.Add(StoreTables.PlacePositions, number, place.Key, position.X, position.Y, position.Z);
            }
        }

        return rows;
    }
}
