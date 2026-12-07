namespace Quartermaster.Voice.Speaking;

/// <summary>The hydrogen at this burn, in minutes; null when there is no reading (<c>HydrogenEndurance</c>).</summary>
public sealed record HydrogenMinutes(DateTimeOffset Time, double? Minutes);

/// <summary>Where the player is: seated as the pilot or not, landed or not, and in the universe with the game running.</summary>
public sealed record FlightState(DateTimeOffset Time, bool Pilot, bool Landed, bool InUniverse);

/// <summary>A tank was refilled, of either fuel, as the recorder confirmed it: a rise of 0.02 or more in all while landed, settled for 5 s.</summary>
public sealed record Refilled(DateTimeOffset Time);

/// <summary>Time passing, so that a callout waiting on a rule's 15 seconds or on the gap between callouts can be due.</summary>
public sealed record CalloutTick(DateTimeOffset Time);

/// <summary>
/// A quantum target set at a named stop, seated as the pilot, with the fuel its route usually takes in this ship
/// (<c>LedgerLegs.Usual</c>, from three legs): one <see cref="TripKind"/> for each kind with a reading now.
/// </summary>
/// <param name="Destination">The target's destination, which a repeat is counted by.</param>
public sealed record TripFuel(DateTimeOffset Time, string Destination, IReadOnlyList<TripKind> Kinds);

/// <summary>
/// What the callouts' rules are fed, each with its time: a case of its own for each kind of input, so that a new one is
/// a compile error until <see cref="Callouts.Take"/> handles it.
/// </summary>
public union CalloutInput(HydrogenMinutes, FlightState, Refilled, CalloutTick, TripFuel)
{
    /// <summary>When the input came.</summary>
    public DateTimeOffset Time => this switch
    {
        HydrogenMinutes hydrogen => hydrogen.Time,
        FlightState flight => flight.Time,
        Refilled refilled => refilled.Time,
        CalloutTick tick => tick.Time,
        TripFuel trip => trip.Time,
    };
}
