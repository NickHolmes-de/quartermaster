using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

public class LedgerStopsTests
{
    private static readonly DateTimeOffset Session = new(2026, 11, 28, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Of_ChargesOfOneShipWithinTenMinutes_AreOneStop()
    {
        var stops = LedgerStops.Of([Cost(0), Cost(4), Cost(13)]);

        Assert.Equal([3], stops.Select(stop => stop.Count));
    }

    [Fact]
    public void Of_AGapOfMoreThanTenMinutes_StartsAStop()
    {
        var stops = LedgerStops.Of([Cost(0), Cost(11)]);

        Assert.Equal([1, 1], stops.Select(stop => stop.Count));
    }

    [Fact]
    public void Of_AnotherShipOrSession_StartsAStop()
    {
        var stops = LedgerStops.Of([Cost(0), Cost(1, ship: "Cutlass"), Cost(2, ship: "Cutlass", session: Session.AddHours(1))]);

        Assert.Equal([1, 1, 1], stops.Select(stop => stop.Count));
    }

    [Fact]
    public void Of_CostsOutOfOrder_AreTakenInTimeOrder()
    {
        var stops = LedgerStops.Of([Cost(30), Cost(0), Cost(5)]);

        Assert.Equal([[0, 5], [30]], stops.Select(stop => stop.Select(cost => (int)(cost.Entry.Time - Session).TotalMinutes).ToArray()));
    }

    [Fact]
    public void Of_NoCosts_IsNoStop()
    {
        Assert.Empty(LedgerStops.Of([]));
    }

    private static PlacedEntry Cost(int minutes, string ship = "Prospector", DateTimeOffset? session = null)
    {
        var time = Session.AddMinutes(minutes);
        var entry = new LedgerEntry(time, time.AddSeconds(-5), -100, IsWatched: true, session ?? Session, null, null);
        return new PlacedEntry(entry, EntryPlace.RunningCost, CostKind: RunningCosts.Unknown, Ship: ship);
    }
}
