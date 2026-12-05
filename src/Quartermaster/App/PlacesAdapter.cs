using Quartermaster.Places;
using Quartermaster.Text;
using Quartermaster.Voice.Llm;

namespace Quartermaster.App;

/// <summary>
/// Maps the store of places, as the app loads it today (docs/locations.md "The Store"), into the store's
/// <c>universe</c> tables of places, their services and their positions (ADR 0026), as a step until the milestone The
/// Universe has the extraction write the universe's database. <c>query</c>'s <c>place_named</c> matches against the
/// store of places itself, and its <c>distance_km</c> reads the positions (<see cref="PlaceFunctions"/>).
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
                Description(place));
            // Only the services the app knows, so that a key a store of places holds beyond them never reaches a query (DATA-17).
            foreach (var service in place.Services.Where(s => Services.All.Contains(s, StringComparer.Ordinal)))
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
