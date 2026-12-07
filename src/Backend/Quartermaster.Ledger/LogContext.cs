namespace Quartermaster.Ledger;

/// <summary>
/// The part of the context that <c>Game.log</c> gives (docs/ledger.md "The Context"): the zones the player is in, the
/// last quantum target's destination, and the last route line. Each is unknown until the log names it, and is kept until it is forgotten
/// at a join or the session's end.
/// </summary>
internal sealed class LogContext
{
    /// <summary><c>inside</c> or <c>outside</c> an armistice zone; null while not known.</summary>
    public string? Armistice { get; private set; }

    /// <summary><c>inside</c> or <c>outside</c> monitored space; null while not known.</summary>
    public string? Monitored { get; private set; }

    /// <summary>The name of the jurisdiction last entered; null while not known.</summary>
    public string? Jurisdiction { get; private set; }

    /// <summary>The last quantum target's destination, until the next target.</summary>
    public string? Destination { get; private set; }

    /// <summary>Follows an armistice zone crossed, and returns the zone as the <c>zone</c> record names it (<see cref="Zones"/>).</summary>
    public string Cross(ArmisticeCrossed zone)
    {
        Armistice = State(zone.Inside);
        return Zones.Armistice;
    }

    /// <summary>Follows monitored space crossed, and returns the zone as the <c>zone</c> record names it.</summary>
    public string Cross(MonitoredCrossed zone)
    {
        Monitored = State(zone.Inside);
        return Zones.Monitored;
    }

    /// <summary>Follows a jurisdiction entered, and returns the zone as the <c>zone</c> record names it.</summary>
    public string Cross(JurisdictionEntered zone)
    {
        Jurisdiction = zone.Jurisdiction;
        return Zones.Jurisdiction;
    }

    /// <summary>The last route line, its start and its time, until the next join or the session's end; null with none.</summary>
    public RouteCalculated? Route { get; private set; }

    /// <summary>Follows a target, which sets the destination; an arrival keeps it, so it needs nothing here.</summary>
    public void Follow(QuantumTargeted target) => Destination = target.Destination;

    /// <summary>Follows a route line, whose start belongs to the target line beside it (docs/ledger.md "The Context").</summary>
    public void Follow(RouteCalculated route) => Route = route;

    private static string State(bool inside) => inside ? ZoneStates.Inside : ZoneStates.Outside;

    /// <summary>The zones and the destination are unknown again.</summary>
    public void Forget()
    {
        Armistice = null;
        Monitored = null;
        Jurisdiction = null;
        Destination = null;
        Route = null;
    }
}
