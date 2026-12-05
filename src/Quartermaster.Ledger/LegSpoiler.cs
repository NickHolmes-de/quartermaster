namespace Quartermaster.Ledger;

/// <summary>What spoils a leg (docs/ledger-legs.md "What Spoils a Leg"), in the order the reasons are checked.</summary>
public enum LegSpoiler
{
    RefilledOnTheWay,
    CutShort,
    NotWatched,
    ShipChanged,
    AsCrew,
    Unnamed,
}
