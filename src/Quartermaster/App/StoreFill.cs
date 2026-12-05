using Quartermaster.Ledger;
using Quartermaster.Places;

namespace Quartermaster.App;

/// <summary>
/// When the crew member's store is filled (ADR 0026, docs/crew-member-store.md "The Tables"): <c>history</c> is built
/// again when the ledger's file or the store of places has changed since its last build, before a query reads it;
/// <c>now</c> is written just before a query runs, and never kept; and the places are written when the store of places
/// changes. The adapters map each source, and every write is made on the dispatcher, through the store's own
/// connections; the ledger is read and derived off it.
/// </summary>
/// <param name="store">The store it writes, which it owns.</param>
/// <param name="load">Reads the ledger's records: <see cref="LedgerRecords.FromFile"/>.</param>
/// <param name="stamp">The ledger's file's length and last write, read before each check, which tells a change by this app or by <c>label</c>.</param>
/// <param name="local">The PC's time zone, which the dates and months are in.</param>
/// <param name="places">The store of places now; null for none.</param>
/// <param name="trip">What the game shows now.</param>
/// <param name="readings">The player's and the ship's readings now, read on the dispatcher; null for none.</param>
/// <param name="chartsDated">Whether the store of places is from another build than the game's (<see cref="PlacesStatus.ChartsDated"/>), read on the dispatcher with the store; null for never.</param>
/// <param name="time">The clock an open run's age is told by; the system's by default. History is built again each hour, so that an age is never an hour out of date.</param>
/// <param name="post">Posts to the dispatcher. An item it drops, as after the dispatcher completes, leaves a wait to its cancellation.</param>
internal sealed class StoreFill(
    CrewStore store,
    Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> load,
    Func<FileStamp> stamp,
    TimeZoneInfo local,
    Func<PlaceIndex?> places,
    Func<TripNow> trip,
    Action<Action> post,
    TimeProvider? time = null,
    Func<NowReadings>? readings = null,
    Func<bool>? chartsDated = null) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    // What history was last built from; read and written only under the gate.
    private (FileStamp Ledger, PlaceIndex? Places, DateTimeOffset Hour)? _built;

    // The store of places last written; read and written only on the dispatcher.
    private PlaceIndex? _placesWritten;
    private bool _placesEver;

    /// <summary>The store's databases, for the queries' read-only connection.</summary>
    public IReadOnlyList<(string Schema, string Uri)> Databases => store.Databases;

    /// <summary>The store of places now, for the places' functions a query calls; null for none.</summary>
    public PlaceIndex? Places => places();

    /// <summary>
    /// What a query does first: builds <c>history</c> again if the ledger or the store of places has changed since its
    /// last build, then writes <c>now</c>, so that a query reads neither stale.
    /// </summary>
    public async Task BeforeQueryAsync(CancellationToken cancellation)
    {
        await HistoryAsync(cancellation);
        await NowAsync(cancellation);
    }

    /// <summary>
    /// Builds <c>history</c> again when the ledger's file or the store of places has changed since its last build:
    /// the file is read and the model derived off the dispatcher, and the tables written on it. A second call meanwhile
    /// waits for the first, and then finds nothing changed.
    /// </summary>
    /// <returns>Whether it was built.</returns>
    public async Task<bool> HistoryAsync(CancellationToken cancellation)
    {
        await _gate.WaitAsync(cancellation);
        try
        {
            // The stamp is taken before the read, so that a write made meanwhile is built at the next call.
            var now = (time ?? TimeProvider.System).GetUtcNow();
            var built = (stamp(), places(), new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero));
            if (_built is { } last && last.Ledger == built.Item1 && ReferenceEquals(last.Places, built.Item2) && last.Hour == built.Item3)
            {
                return false;
            }

            var records = await load(cancellation);
            var rows = HistoryAdapter.Rows(records, local, built.Item2, time);
            await OnDispatcher(() => store.Write(rows), cancellation);
            _built = built;
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Writes <c>now</c> from what the game shows, on the dispatcher. The trip's fuel is worked out from the ledger's
    /// records, read here and not kept, and only when a ship and a target are set, since else it holds only the reason.
    /// </summary>
    public async Task NowAsync(CancellationToken cancellation)
    {
        // What the game shows is read on the dispatcher, where the game-state layer changes it.
        TripNow? now = null;
        NowReadings? read = null;
        await OnDispatcher(
            () =>
            {
                now = trip();
                read = readings?.Invoke();
            },
            cancellation);
        var records = now!.Ship is not null && now.Target is not null ? await load(cancellation) : null;
        // The store and whether it is dated are read together on the dispatcher, where both change.
        await OnDispatcher(() => store.Write(NowAdapter.Rows(now, places(), records, read, chartsDated?.Invoke() ?? false)), cancellation);
    }

    /// <summary>
    /// Writes the places when the store of places is another than the one last written, or none was; on the
    /// dispatcher, where the store of places changes.
    /// </summary>
    /// <returns>Whether they were written.</returns>
    public bool PlacesChanged()
    {
        var index = places();
        if (_placesEver && ReferenceEquals(index, _placesWritten))
        {
            return false;
        }

        store.Write(PlacesAdapter.Rows(index));
        _placesWritten = index;
        _placesEver = true;
        return true;
    }

    private Task OnDispatcher(Action write, CancellationToken cancellation)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        post(() =>
        {
            // A caller that has stopped waiting wants nothing written.
            if (cancellation.IsCancellationRequested)
            {
                done.SetCanceled(cancellation);
                return;
            }

            try
            {
                write();
                done.SetResult();
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        });

        // Once the caller has stopped waiting, nothing else observes a failure, which the next build tries again.
        _ = done.Task.ContinueWith(static task => _ = task.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        return done.Task.WaitAsync(cancellation);
    }

    public void Dispose()
    {
        _gate.Dispose();
        store.Dispose();
    }
}

/// <summary>A file's length and last write, which tell that it changed; both 0 for a file that is missing.</summary>
internal readonly record struct FileStamp(long Length, DateTime Written)
{
    /// <summary>The stamp of the file at <paramref name="path"/> now.</summary>
    public static FileStamp Of(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? new FileStamp(file.Length, file.LastWriteTimeUtc) : default;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Gone or locked between the check and the read: taken as missing, so that the next check builds again.
            return default;
        }
    }
}
