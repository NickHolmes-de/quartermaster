namespace Quartermaster.Ledger;

/// <summary>The movement states of a context's <c>seat</c> that the rules read, as the game names them.</summary>
public static class Seats
{
    public const string Seated = "SEATED";
    public const string OnFoot = "ON_FOOT";

    /// <summary>
    /// The one rule for sitting as the pilot: seated, in the pilot's role. The ledger's context and
    /// <see cref="CurrentTrip"/> both read it, so that the reports, the tools and the callouts agree.
    /// </summary>
    public static bool IsPilotSeated(string? seat, string? role) => seat == Seated && role == CrewRoles.Pilot;
}
