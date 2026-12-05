using Quartermaster.Logging;
using Quartermaster.Store.Queries;
using Quartermaster.Voice.Llm;

namespace Quartermaster.App;

/// <summary>
/// The LLM's <c>query</c> over the crew member's store (ADR 0025, docs/crew-member-query.md "The Query"): before each
/// query the store is made fresh (<see cref="StoreFill.BeforeQueryAsync"/>), and the query runs on the guarded
/// read-only connection, which attaches the store's databases (<see cref="StoreFill.Databases"/>) with the views over
/// them (<see cref="QueryViews.Open"/>) and the places' functions over the store of places the app holds (<see
/// cref="PlaceFunctions"/>), opened at the first query and kept. One query runs at a time, off the dispatcher. With no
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
    private PlaceFunctions? _functions;
    private StoreQueryTool? _tool;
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

            if (_tool is null || !ReferenceEquals(_openedOn, store))
            {
                Close();
                _functions = PlaceFunctions.On(store.Databases, () => store.Places);
                _connection = QueryViews.Open(store.Databases, _functions.All);
                (_tool, _openedOn) = (new StoreQueryTool(_connection), store);
            }

            return _tool.Run(sql);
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

    /// <summary>Closes the queries' connection and the places' functions; under the gate.</summary>
    private void Close()
    {
        _connection?.Dispose();
        _functions?.Dispose();
        (_connection, _functions, _tool, _openedOn) = (null, null, null, null);
    }
}
