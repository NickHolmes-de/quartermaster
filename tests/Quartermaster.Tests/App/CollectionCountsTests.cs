using Quartermaster.App;
using Quartermaster.Logging;
using Quartermaster.Tests.Voice;

namespace Quartermaster.Tests.App;

public sealed class CollectionCountsTests : IDisposable
{
    private readonly StringWriter _text = new();
    private readonly TimerTime _time = new();
    private readonly AppLog _log;

    public CollectionCountsTests() => _log = new AppLog(_text, TimeProvider.System, profile: null);

    public void Dispose()
    {
        _log.Dispose();
        _text.Dispose();
    }

    private string[] Lines() =>
        _text.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public void Start_WritesEachGenerationsCount_AndSchedulesTheNext()
    {
        using var counts = new CollectionCounts(_log, _time, generation => (generation + 1) * 10);

        counts.Start();

        Assert.EndsWith("INFO Garbage collections: gen 0 10, gen 1 20, gen 2 30", Assert.Single(Lines()), StringComparison.Ordinal);
        Assert.Equal(CollectionCounts.Interval, _time.LastDue);
    }

    [Fact]
    public void TheTimer_WritesALineEachTimeItFires()
    {
        var collections = 0;
        using var counts = new CollectionCounts(_log, _time, _ => collections);
        counts.Start();

        collections = 7;
        _time.FireAll();

        Assert.EndsWith("gen 0 7, gen 1 7, gen 2 7", Lines()[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void Stop_WritesTheLastLine_AndStopsTheTimer()
    {
        using var counts = new CollectionCounts(_log, _time, _ => 1);
        counts.Start();

        counts.Stop();

        Assert.Equal(2, Lines().Length);
        Assert.Equal(0, _time.Pending);
    }
}
