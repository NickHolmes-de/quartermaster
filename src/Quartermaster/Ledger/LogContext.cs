namespace Quartermaster.Ledger;

/// <summary>
/// The part of the context that <c>Game.log</c> gives (docs/ledger.md "The Context"): the zones the player is in, and
/// the last quantum target's destination. Each is unknown until the log names it, and is kept until it is forgotten
/// at a join or the session's end.
/// </summary>
internal sealed class LogContext
{
    private const string Inside = "inside";
    private const string Outside = "outside";

    /// <summary><c>inside</c> or <c>outside</c> an armistice zone; null while not known.</summary>
    public string? Armistice { get; private set; }

    /// <summary><c>inside</c> or <c>outside</c> monitored space; null while not known.</summary>
    public string? Monitored { get; private set; }

    /// <summary>The name of the jurisdiction last entered; null while not known.</summary>
    public string? Jurisdiction { get; private set; }

    /// <summary>The last quantum target's destination, until the next target.</summary>
    public string? Destination { get; private set; }

    /// <summary>Follows a zone crossed, and returns the zone as the <c>zone</c> record names it (<see cref="Zones"/>).</summary>
    public string Cross(ZoneCrossed zone)
    {
        var state = zone.Inside ? Inside : Outside;
        switch (zone.Zone)
        {
            case ZoneKind.Armistice:
                Armistice = state;
                return Zones.Armistice;
            case ZoneKind.Monitored:
                Monitored = state;
                return Zones.Monitored;
            default:
                Jurisdiction = zone.Jurisdiction;
                return Zones.Jurisdiction;
        }
    }

    /// <summary>Follows a jump: a target sets the destination, and an arrival keeps it.</summary>
    public void Follow(QuantumJump jump)
    {
        if (!jump.Arrived)
        {
            Destination = jump.Destination;
        }
    }

    /// <summary>The zones and the destination are unknown again.</summary>
    public void Forget()
    {
        Armistice = null;
        Monitored = null;
        Jurisdiction = null;
        Destination = null;
    }
}
