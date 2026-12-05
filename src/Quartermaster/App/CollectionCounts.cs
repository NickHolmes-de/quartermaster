using Quartermaster.Logging;

namespace Quartermaster.App;

/// <summary>
/// Writes the garbage collections of each generation since the app started to its log, every
/// <see cref="Interval"/> and at shutdown, so that they can be read after a session without a package or a tool
/// attached to the process (docs/app-measuring.md "Measuring").
/// </summary>
/// <param name="count">The collections of a generation so far: <see cref="GC.CollectionCount(int)"/>, unless a test
/// gives another.</param>
internal sealed class CollectionCounts(AppLog log, TimeProvider time, Func<int, int>? count = null) : IDisposable
{
    /// <summary>The time between two lines.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    /// <summary>The start of each line, which <c>scripts/measure.ps1</c> looks for.</summary>
    public const string Prefix = "Garbage collections:";

    private readonly Func<int, int> _count = count ?? GC.CollectionCount;
    private ITimer? _timer;

    /// <summary>Writes a line now, and one every <see cref="Interval"/> after.</summary>
    public void Start()
    {
        Write();
        _timer = time.CreateTimer(_ => Write(), null, Interval, Interval);
    }

    /// <summary>Writes one line: the collections of generations 0, 1 and 2 so far.</summary>
    public void Write() =>
        log.Info($"{Prefix} gen 0 {_count(0)}, gen 1 {_count(1)}, gen 2 {_count(2)}");

    /// <summary>Stops the lines and writes the last one.</summary>
    public void Stop()
    {
        Dispose();
        Write();
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _timer = null;
    }
}
