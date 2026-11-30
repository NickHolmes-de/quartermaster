namespace Quartermaster.Voice.Llm;

/// <summary>
/// The ledger's queries, run by the executable from the same methods as the console report and returned as the
/// allow-list's records, so that <c>Quartermaster.Voice</c> needs no reference to the ledger and a test stands in for it
/// (docs/voice.md "The Ledger's Queries as Tools", "Where the Code Lives").
/// </summary>
public interface ILedgerQueries
{
    Task<EarningsResult> EarningsAsync(LedgerPeriod period, EarningsBy by, CancellationToken cancellation);

    /// <param name="activity">One of the four activities, or null for any.</param>
    Task<RecentRunsResult> RecentRunsAsync(int count, string? activity, CancellationToken cancellation);

    Task<RunningCostsResult> RunningCostsAsync(LedgerPeriod period, CancellationToken cancellation);

    Task<LedgerStatusResult> StatusAsync(CancellationToken cancellation);

    /// <param name="currentShip">Only the ship the player sits in; else every ship.</param>
    Task<FuelRoutesResult> FuelRoutesAsync(bool currentShip, CancellationToken cancellation);

    /// <summary>The fuel the next leg usually takes, for the ship, stop, target and fuel the game shows now.</summary>
    Task<UsualFuelResult> UsualFuelAsync(CancellationToken cancellation);
}

/// <summary>
/// The hourly bound on exchanges with cloud services (CLOUD-7): at most 60 start in any 60 minutes. The start times are
/// kept in memory only, and an exchange counts once it starts, whether it ends in an answer or not.
/// </summary>
public sealed class ExchangeBudget(TimeProvider time)
{
    /// <summary>The most exchanges in <see cref="Window"/>.</summary>
    public const int Most = 60;

    public static readonly TimeSpan Window = TimeSpan.FromMinutes(60);

    private readonly Lock _gate = new();
    private readonly Queue<DateTimeOffset> _starts = new();

    /// <summary>Counts an exchange that starts now; false, counting nothing, when the bound is reached.</summary>
    public bool TryStart()
    {
        var now = time.GetUtcNow();
        lock (_gate)
        {
            while (_starts.Count > 0 && now - _starts.Peek() >= Window)
            {
                _starts.Dequeue();
            }

            if (_starts.Count >= Most)
            {
                return false;
            }

            _starts.Enqueue(now);
            return true;
        }
    }
}
