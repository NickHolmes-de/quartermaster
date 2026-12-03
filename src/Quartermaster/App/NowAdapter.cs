using Quartermaster.Ledger;
using Quartermaster.Places;
using Quartermaster.Voice.Llm;

namespace Quartermaster.App;

/// <summary>
/// Maps what the game shows now into the store's <c>now</c> table (ADR 0026): where the player is, the ship and whether
/// they pilot it, its fuels as shares, the quantum target and whether it has landed, from <see cref="CurrentTrip"/>, the
/// one owner of the seat, the ship and the landing (docs/app.md "The Wiring"), whose fuels are the game-state layer's as
/// the recorder takes them. Never the vitals, which leave only through <c>player_status</c> (DATA-23).
/// </summary>
internal static class NowAdapter
{
    /// <param name="trip">What the game shows now.</param>
    /// <param name="places">The store of places, which finds where the player is; null for none, and then the raw names.</param>
    /// <returns>One row, or none when nothing is known: no place, no ship and no target, as while the game is not running.</returns>
    public static StoreRows Rows(TripNow trip, PlaceIndex? places)
    {
        ArgumentNullException.ThrowIfNull(trip);
        var rows = new StoreRows(StoreTables.Now);

        // Where the player is, as the place tools find it (docs/locations.md "Where the Player Is"); with no store, the
        // stop or the route's start as the ledger names them.
        string? place, body = null, system = null;
        if (places?.PlayerAt(trip.Start, trip.Stop, trip.Target) is { } at)
        {
            place = at.Name;
            body = places.BodyOf(at)?.Name;
            system = places.SystemOf(at)?.Name;
        }
        else
        {
            place = places is null ? trip.Stop ?? trip.Start : null;
        }

        var target = HistoryAdapter.Named(trip.Target, places).Name;
        if (place is null && trip.Ship is null && target is null)
        {
            return rows;
        }

        // A fuel is a reading only once it has been above 0 since the player sat down (docs/ledger.md "The Ship's Fuel").
        var seated = trip.Ship is not null;
        rows.Add(StoreTables.State,
            place, body, system, HistoryAdapter.ShipName(trip.Ship), trip.Ship,
            seated ? (trip.Pilot ? StoreTables.Yes : StoreTables.No) : null,
            seated && trip.HydrogenSeen ? trip.Hydrogen : null,
            seated && trip.QuantumSeen ? trip.Quantum : null,
            target,
            seated ? (trip.Landed ? StoreTables.Yes : StoreTables.No) : null);
        return rows;
    }
}
