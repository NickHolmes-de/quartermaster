using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

public sealed class LogContextTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly LogContext _context = new();

    [Fact]
    public void ZonesCrossed_AreKeptAndNamedAsTheRecordNamesThem()
    {
        Assert.Equal(Zones.Armistice, _context.Cross(new ZoneCrossed(ZoneKind.Armistice, Inside: true, T0)));
        Assert.Equal(Zones.Monitored, _context.Cross(new ZoneCrossed(ZoneKind.Monitored, Inside: false, T0)));
        Assert.Equal(Zones.Jurisdiction, _context.Cross(new ZoneCrossed(ZoneKind.Jurisdiction, Inside: true, T0, "UEE")));

        Assert.Equal("inside", _context.Armistice);
        Assert.Equal("outside", _context.Monitored);
        Assert.Equal("UEE", _context.Jurisdiction);
    }

    [Fact]
    public void ATarget_SetsTheDestinationAndAnArrivalKeepsIt()
    {
        _context.Follow(new QuantumJump(Arrived: false, T0, "Example Station"));
        _context.Follow(new QuantumJump(Arrived: true, T0));

        Assert.Equal("Example Station", _context.Destination);
    }

    [Fact]
    public void Forget_LeavesNothingKnown()
    {
        _context.Cross(new ZoneCrossed(ZoneKind.Armistice, Inside: true, T0));
        _context.Cross(new ZoneCrossed(ZoneKind.Jurisdiction, Inside: true, T0, "UEE"));
        _context.Follow(new QuantumJump(Arrived: false, T0, "Example Station"));

        _context.Forget();

        Assert.Null(_context.Armistice);
        Assert.Null(_context.Monitored);
        Assert.Null(_context.Jurisdiction);
        Assert.Null(_context.Destination);
    }
}
