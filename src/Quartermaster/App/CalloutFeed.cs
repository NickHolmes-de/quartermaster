using Quartermaster.GameState;
using Quartermaster.Ledger;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.App;

/// <summary>
/// The callouts' input (docs/voice.md "Hydrogen at This Burn"): it follows the game through <see cref="CurrentTrip"/>,
/// the one owner of the ship, the seat and the landing (docs/app.md "The Wiring"), and turns what that shows into the
/// callouts' cases: <see cref="FlightState"/> when the flight changes, <see cref="HydrogenMinutes"/> from its own
/// <see cref="HydrogenEndurance"/>, and <see cref="Refilled"/> at the recorder's confirmed refill. So the hydrogen at
/// this burn, <c>usual_fuel</c> and the trip's callout read one ship, and forget it at the same moment. A plain class,
/// fed on the dispatcher, so that a test drives it with made-up input and no app.
/// </summary>
/// <param name="trip">The current trip, which only this feed hands the input to, so that it has always followed an input first.</param>
/// <param name="time">The clock, for an input that carries no time.</param>
/// <param name="callout">Takes each of the callouts' cases.</param>
internal sealed class CalloutFeed(CurrentTrip trip, TimeProvider time, Action<CalloutInput> callout)
{
    private readonly HydrogenEndurance _hydrogen = new();
    private Flight _flight;

    /// <summary>
    /// Takes one input of the recorder's, after the recorder: the trip follows it, and a change of the flight or a new
    /// hydrogen reading goes on to the callouts. A change of ship, leaving the pilot's seat, a landing or a take-off and
    /// the stream going down start the hydrogen's measuring again, so that a rate from another moment is never used.
    /// </summary>
    public void Take(GameEvent input)
    {
        trip.Take(input);
        switch (input)
        {
            case FuelRead { Fuel: FuelKind.Hydrogen } fuel:
                Hydrogen(fuel.Value);
                break;
            case ShipFacts facts:
                Follow(facts.Time, inUniverse: true);
                break;
            case StreamChanged { Up: false } or GameStopped:
                Follow(time.GetUtcNow(), inUniverse: false);
                break;
            default:
                // The trip may have forgotten the ship, as at leaving the server.
                Follow(time.GetUtcNow(), _flight.InUniverse);
                break;
        }
    }

    /// <summary>
    /// A refill the recorder confirmed, of either fuel (<c>RefillWatch</c>, docs/ledger.md "The Ship's Fuel"): the
    /// callouts' repeats start again, and a hydrogen refill starts the measuring again.
    /// </summary>
    public void Refilled(FuelKind fuel, DateTimeOffset at)
    {
        if (fuel == FuelKind.Hydrogen)
        {
            _hydrogen.Reset();
        }

        callout(new Refilled(at));
    }

    /// <summary>Hands the callouts the flight and the hydrogen as they are now, as when voice is switched on.</summary>
    public void Again()
    {
        var at = time.GetUtcNow();
        callout(new FlightState(at, _flight.Pilot, _flight.Landed, _flight.InUniverse));
        callout(new HydrogenMinutes(at, _hydrogen.MinutesLeft(at)));
    }

    /// <summary>The hydrogen now for the reading's tool, from the same ship and measuring as the callouts.</summary>
    public HydrogenNow Reading(DateTimeOffset at)
    {
        var now = trip.Now;
        return new HydrogenNow(now.Ship, now.Pilot, now.Landed, now.Hydrogen, _hydrogen.MinutesLeft(at));
    }

    private void Hydrogen(Sample? value)
    {
        // Unknown over unknown is no change, as the layer's first call at subscribing is.
        if (value is null && _hydrogen.Now is null)
        {
            return;
        }

        var at = value?.Time ?? time.GetUtcNow();
        if (value is { } known)
        {
            _hydrogen.Take(known.Number, known.Time);
        }
        else
        {
            _hydrogen.Reset();
        }

        callout(new HydrogenMinutes(at, _hydrogen.MinutesLeft(at)));
    }

    private void Follow(DateTimeOffset at, bool inUniverse)
    {
        var now = trip.Now;
        var flight = new Flight(now.Ship, now.Pilot, now.Landed, inUniverse);
        if (flight == _flight)
        {
            return;
        }

        if (flight.Ship != _flight.Ship || (_flight.Pilot && !flight.Pilot) || flight.Landed != _flight.Landed || !inUniverse)
        {
            _hydrogen.Reset();
        }

        _flight = flight;
        callout(new FlightState(at, flight.Pilot, flight.Landed, inUniverse));
        callout(new HydrogenMinutes(at, _hydrogen.MinutesLeft(at)));
    }

    private readonly record struct Flight(string? Ship, bool Pilot, bool Landed, bool InUniverse);
}
