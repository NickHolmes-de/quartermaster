using Mags.Logging;
using Mags.Store.Queries;
using Mags.Voice.Llm;

namespace Mags.App;

/// <summary>
/// The LLM's <c>query</c> over the crew member's store (ADR 0025, docs/crew-member-query.md "The Query"): before each
/// query the store is made fresh (<see cref="StoreFill.BeforeQueryAsync"/>), and the query runs on the guarded
/// read-only connection, which attaches the store's databases (<see cref="StoreFill.Databases"/>) with the views over
/// them (<see cref="QueryViews.Open"/>) and the places' functions over the store of places the app holds (<see
/// cref="PlaceFunctions"/>), opened at the first query and kept; the universe's names (docs/voice-llm.md "One Exchange") are read on it, and
/// kept while the store of places is the same one. One query runs at a time, off the dispatcher. With no
/// store, as when SQLite failed to open it, or one that can't be made fresh or opened, a query is answered <see
/// cref="StoreQueryTool.NoStoreNote"/>, and the failure is logged by its type alone (DATA-6).
/// </summary>
/// <param name="fill">The store's filling, once it is open; null before, and when SQLite failed to open it.</param>
internal sealed class StoreQueries(Func<StoreFill?> fill, AppLog log) : IStoreQueries, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    // Read and written only under the gate.
    private StoreFill? _openedOn;
    private QueryConnection? _connection;
    private StoreQueryTool? _tool;
    private UniverseNames? _names;
    private object? _namesFor;
    private bool _disposed;

    public async Task<StoreQueryRun> RunAsync(string sql, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(sql);
        if (Volatile.Read(ref _disposed) || fill() is not { } store)
        {
            return StoreQueryTool.NoStore(sql);
        }

        try
        {
            await store.BeforeQueryAsync(cancellation);
        }
        catch (ObjectDisposedException)
        {
            // The app is shutting down, and the store went with it.
            return StoreQueryTool.NoStore(sql);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.Error("The crew member's store could not be made fresh for a query", e);
            return StoreQueryTool.NoStore(sql);
        }

        await _gate.WaitAsync(cancellation);
        try
        {
            if (_disposed)
            {
                return StoreQueryTool.NoStore(sql);
            }

            return Tool(store).Run(sql);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.Error("A query of the crew member's store failed", e);
            return StoreQueryTool.NoStore(sql);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// The universe's names (docs/voice-llm.md "One Exchange"), read on the queries' connection, opened as for a query, and kept while the
    /// store of places is the same one, since the universe's file is loaded into the store as the store of places is
    /// read from it (<see cref="PlacesStatus"/>), so that names written since are never read from an older copy. A read
    /// refused, as one past its 250 ms, gives none, kept as a read is, so that no exchange waits on it again until the
    /// store of places changes; one that throws gives none, is logged by its type alone (DATA-6), and is tried again at
    /// the next exchange.
    /// </summary>
    public async Task<UniverseNames> NamesAsync(CancellationToken cancellation)
    {
        if (Volatile.Read(ref _disposed) || fill() is not { } store)
        {
            return UniverseNames.None;
        }

        await _gate.WaitAsync(cancellation);
        try
        {
            if (_disposed)
            {
                return UniverseNames.None;
            }

            var tool = Tool(store);
            var places = store.Places;
            if (_names is null || !ReferenceEquals(_namesFor, places))
            {
                (_names, _namesFor) = (tool.ReadNames(), places);
            }

            return _names;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.Error("The universe's names could not be read", e);
            return UniverseNames.None;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The query tool over <paramref name="store"/>, its connection opened at the first call and kept; under the gate.</summary>
    private StoreQueryTool Tool(StoreFill store)
    {
        if (_tool is null || !ReferenceEquals(_openedOn, store))
        {
            Close();
            var functions = new PlaceFunctions(() => store.Places);
            _connection = QueryViews.Open(store.Databases, functions.All);
            (_tool, _openedOn) = (new StoreQueryTool(_connection), store);
        }

        return _tool;
    }

    /// <summary>
    /// Closes the queries' connection, once a query running now has ended; a query after it is answered with no store.
    /// The gate is left undisposed, so that a query still arriving finds it and is answered so, rather than throwing; it
    /// holds no wait handle, since nothing reads its <c>AvailableWaitHandle</c>.
    /// </summary>
    public void Dispose()
    {
        _gate.Wait();
        try
        {
            Volatile.Write(ref _disposed, true);
            Close();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Closes the queries' connection; under the gate.</summary>
    private void Close()
    {
        _connection?.Dispose();
        (_connection, _tool, _openedOn, _names, _namesFor) = (null, null, null, null, null);
    }
}
