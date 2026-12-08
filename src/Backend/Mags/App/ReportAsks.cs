using Mags.Places;
using Mags.Ledger;
using Mags.Logging;
using Mags.Protocol;
using Mags.Reports;

namespace Mags.App;

/// <summary>
/// Answers the report window's <see cref="UiMessage.AskReport"/> (docs/overlay.md "The Report Window"): checks the period
/// (LOCAL-16), then works the report out off the dispatcher, from the ledger's records as the debriefs read them, one at a
/// time, and sends the months it offers and a page for each of its pages. An ask made while another is worked out follows
/// it, the latest only, so that a player clicking through the months reads the ledger once at a time. It needs no
/// overlay, so that the report is there with the overlay off. The shutdown stops it (<see cref="Stop"/>).
/// </summary>
internal sealed class ReportAsks : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> _load;
    private readonly Func<PlaceIndex?> _places;
    private readonly TimeZoneInfo _local;
    private readonly TimeProvider _time;
    private readonly Action<Action> _post;
    private readonly Action<AppMessage> _send;
    private readonly AppLog _log;
    private readonly Func<ContractFactions>? _factions;
    private readonly Lock _gate = new();

    // Whether a working-out runs, and the period asked for meanwhile, if any; under the gate.
    private bool _running;
    private string? _next;

    /// <param name="load">Reads the ledger's records: <see cref="LedgerRecords.FromFile"/>.</param>
    /// <param name="places">The store of places loaded now, which names the stops; null names them as the ledger keeps them.</param>
    /// <param name="post">Posts to the dispatcher, unless the shutdown has begun.</param>
    /// <param name="send">Sends a message to the UI, on the dispatcher.</param>
    /// <param name="factions">The universe's files' factions of contracts now, as the console's report takes them.</param>
    public ReportAsks(
        Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> load,
        Func<PlaceIndex?> places,
        TimeZoneInfo local,
        TimeProvider time,
        Action<Action> post,
        Action<AppMessage> send,
        AppLog log,
        Func<ContractFactions>? factions = null)
    {
        _load = load;
        _places = places;
        _local = local;
        _time = time;
        _post = post;
        _send = send;
        _log = log;
        _factions = factions;
    }

    /// <summary>
    /// Stops the working-out, as the shutdown begins: its read of the ledger is cancelled, and nothing more is worked out.
    /// </summary>
    public void Stop() => _stop.Cancel();

    public void Dispose() => _stop.Dispose();

    /// <summary>The last working-out handed off the dispatcher, so that a test can wait for it.</summary>
    internal Task Working { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// On the dispatcher: the window asked for <paramref name="period"/>. A period not well formed is refused and logged
    /// with no part of it, since it came from the other side of the pipe.
    /// </summary>
    public void Ask(string? period)
    {
        if (!ReportPeriod.IsWellFormed(period))
        {
            _log.Warning("A report was asked for a period that is not one, and is not worked out");
            return;
        }

        lock (_gate)
        {
            _next = period;
            if (_running)
            {
                return;
            }

            _running = true;
        }

        Working = Task.Run(WorkAsync);
    }

    private async Task WorkAsync()
    {
        while (true)
        {
            string period;
            lock (_gate)
            {
                if (_next is not { } next || _stop.IsCancellationRequested)
                {
                    _running = false;
                    return;
                }

                period = next;
                _next = null;
            }

            try
            {
                var records = await _load(_stop.Token);
                var report = LedgerMeasures.Report(records, _local, _factions?.Invoke());
                var legs = LedgerLegs.Report(records, StopNames.KeysThrough(_places), StopNames.StartsThrough(_places));
                var months = ReportPages.Months(report);
                var pages = ReportPages.Of(period, report, legs, _local, _time.GetUtcNow(), StopNames.Through(_places));
                _post(() =>
                {
                    _send(new AppMessage.ReportPeriods(months));
                    foreach (var page in pages)
                    {
                        _send(page);
                    }
                });
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested)
            {
                // The shutdown stopped it.
            }
            catch (Exception e)
            {
                _log.Error("The report could not be worked out", e);
            }
        }
    }
}
