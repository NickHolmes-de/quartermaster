using Mags.GameState;
using Mags.Ledger;
using Mags.Protocol;
using Mags.Voice.Speaking;

namespace Mags.App;

/// <summary>
/// The hydrogen and trip fuel panels' readings (docs/overlay.md "The Readings"), worked out in the background app from the
/// callouts' own input, so that the panel and the callout read the same figures, and sent only when a shown value
/// changes, so that the UI draws only then (docs/app-measuring.md "The UI Executable"). A plain class, fed on the
/// dispatcher, so that a test drives it with made-up input and no app.
/// </summary>
/// <param name="trip">What the game shows now: <see cref="CurrentTrip.Now"/>, read on the dispatcher.</param>
/// <param name="time">The clock the hydrogen's gap is measured on, the same for every input whatever time it carries.</param>
internal sealed class OverlayReadings(Func<TripNow> trip, TimeProvider time)
{
    /// <summary>The least time between two sends of the hydrogen's minutes, since a minute's figure moves slowly.</summary>
    public static readonly TimeSpan HydrogenGap = TimeSpan.FromSeconds(5);

    /// <summary>The most minutes sent, so that a burn too slow to matter never overflows the figure.</summary>
    public const int MostMinutes = 9999;

    private double? _minutes;
    private bool _pilot;
    private bool _landed;
    private bool _inUniverse;
    private int? _hydrogenSent;
    private DateTimeOffset? _hydrogenSentAt;

    // The trip whose check is shown: its ship and destination, which the reading ends with.
    private (string Ship, string Destination)? _held;
    private IReadOnlyList<TripFuelKind>? _tripSent;

    /// <summary>The readings now, as a UI connects or the overlay is switched on, none included.</summary>
    public IReadOnlyList<AppMessage> Now() => [new AppMessage.HydrogenReading(_hydrogenSent), new AppMessage.TripFuelReading(_tripSent)];

    /// <summary>
    /// Takes one of the callouts' inputs, on the dispatcher, after the callouts' rules, and returns the readings whose
    /// shown value it changed. The hydrogen's minutes are sent at most once every <see cref="HydrogenGap"/>, a change held
    /// back until time passes; its turning known or unknown is sent at once, so that a reading is never shown after it
    /// is gone. The trip's reading is sent as its check comes with other figures, and null once the target is cleared or
    /// changed, or the player leaves the pilot's seat or the ship.
    /// </summary>
    public IReadOnlyList<AppMessage> Take(CalloutInput input)
    {
        var sent = new List<AppMessage>(2);
        switch (input)
        {
            case HydrogenMinutes hydrogen:
                _minutes = hydrogen.Minutes;
                break;
            case FlightState flight:
                (_pilot, _landed, _inUniverse) = (flight.Pilot, flight.Landed, flight.InUniverse);
                break;
            case TripFuel check when Checked(check) is { } reading:
                sent.Add(reading);
                break;
            case TripFuel or Refilled or CalloutTick:
                break;
        }

        if (Hydrogen() is { } minutes)
        {
            sent.Add(minutes);
        }

        if (TripEnded())
        {
            sent.Add(new AppMessage.TripFuelReading(null));
        }

        return sent;
    }

    /// <summary>
    /// A quantum target was set, on the dispatcher: the trip's reading held ends, since it was worked out for another
    /// target or from another place, and the check of this one, if it has a usual leg, comes after. Returns the reading's
    /// end, or none when none was held.
    /// </summary>
    public IReadOnlyList<AppMessage> Targeted()
    {
        if (_held is null)
        {
            return [];
        }

        _held = null;
        _tripSent = null;
        return [new AppMessage.TripFuelReading(null)];
    }

    /// <summary>The whole minutes shown: only seated as the pilot, in flight, in the universe and with a reading.</summary>
    private int? Shown() =>
        _pilot && !_landed && _inUniverse && _minutes is { } minutes and >= 0
            ? (int)Math.Floor(Math.Min(minutes, MostMinutes))
            : null;

    private AppMessage.HydrogenReading? Hydrogen()
    {
        var shown = Shown();
        if (shown == _hydrogenSent)
        {
            return null;
        }

        // A change of the minutes waits for the gap; turning known or unknown does not.
        var now = time.GetUtcNow();
        var minutesChanged = shown is not null && _hydrogenSent is not null;
        if (minutesChanged && _hydrogenSentAt is { } last && now - last < HydrogenGap)
        {
            return null;
        }

        _hydrogenSent = shown;
        _hydrogenSentAt = now;
        return new AppMessage.HydrogenReading(shown);
    }

    /// <summary>
    /// A trip's check came: held when the player still sits as the pilot with that target set, since it was worked out off
    /// the dispatcher, and returned when its figures differ from those shown; one that came too late is dropped, and ends
    /// the reading held.
    /// </summary>
    private AppMessage.TripFuelReading? Checked(TripFuel check)
    {
        var now = trip();
        if (!now.Pilot || now.Ship is not { } ship || now.Target != check.Destination)
        {
            return null;
        }

        IReadOnlyList<TripFuelKind> kinds = [.. check.Kinds.Select(Kind)];
        var same = _held == (ship, check.Destination) && _tripSent is { } shown && shown.SequenceEqual(kinds);
        _held = (ship, check.Destination);
        _tripSent = kinds;
        return same ? null : new AppMessage.TripFuelReading(kinds);
    }

    /// <summary>Whether a trip's reading was held and its conditions no longer hold: it is then forgotten.</summary>
    private bool TripEnded()
    {
        if (_held is not { } held)
        {
            return false;
        }

        var now = trip();
        if (now.Pilot && now.Ship == held.Ship && now.Target == held.Destination)
        {
            return false;
        }

        _held = null;
        _tripSent = null;
        return true;
    }

    private static TripFuelKind Kind(TripKind kind) => new(
        kind.Kind == FuelKind.Hydrogen ? FuelName.Hydrogen : FuelName.Quantum,
        kind.Legs,
        kind.Median,
        kind.LeftAfterMedian,
        kind.Most,
        kind.LeftAfterMost,
        TripFuelKind.VerdictOf(kind.LeftAfterMedian, kind.LeftAfterMost));
}
