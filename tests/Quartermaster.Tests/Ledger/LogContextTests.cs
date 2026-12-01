using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

public sealed class LogContextTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly LogContext _context = new();

    [Fact]
    public void ZonesCrossed_AreKeptAndNamedAsTheRecordNamesThem()
    {
        Assert.Equal(Zones.Armistice, _context.Cross(new ArmisticeCrossed(Inside: true, T0)));
        Assert.Equal(Zones.Monitored, _context.Cross(new MonitoredCrossed(Inside: false, T0)));
        Assert.Equal(Zones.Jurisdiction, _context.Cross(new JurisdictionEntered(T0, "UEE")));

        Assert.Equal("inside", _context.Armistice);
        Assert.Equal("outside", _context.Monitored);
        Assert.Equal("UEE", _context.Jurisdiction);
    }

    [Fact]
    public void ATarget_SetsTheDestination()
    {
        _context.Follow(new QuantumTargeted(T0, "Example Station"));

        Assert.Equal("Example Station", _context.Destination);
    }

    [Fact]
    public void Forget_LeavesNothingKnown()
    {
        _context.Cross(new ArmisticeCrossed(Inside: true, T0));
        _context.Cross(new JurisdictionEntered(T0, "UEE"));
        _context.Follow(new QuantumTargeted(T0, "Example Station"));

        _context.Forget();

        Assert.Null(_context.Armistice);
        Assert.Null(_context.Monitored);
        Assert.Null(_context.Jurisdiction);
        Assert.Null(_context.Destination);
    }
}
