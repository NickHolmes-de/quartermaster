using Mags.Places;
using Mags.Store.Sqlite;
using Mags.Voice.Llm;

namespace Mags.App;

/// <summary>
/// The crew member's store as the app writes it (docs/crew-member-store.md "The Tables"): one SQLite <c>memdb</c> database for each of
/// <see cref="StoreTables.Schemas"/>, with its tables, held open through a writer's connection of its own, since a
/// <c>memdb</c> database lives only while a connection to it is open. The LLM's queries read the same databases through
/// a read-only connection of their own (docs/crew-member-query.md), by <see cref="Databases"/>. Nothing of it is ever on the disk: the
/// databases are in memory, and so is SQLite's temporary storage. Written on the dispatcher only.
/// </summary>
internal sealed class CrewStore : IDisposable
{
    /// <summary>How long a write waits for a reader's lock before it fails: longer than a query may run.</summary>
    public static readonly TimeSpan BusyWait = TimeSpan.FromSeconds(1);

    private readonly Dictionary<string, SqliteConnection> _writers = new(StringComparer.Ordinal);

    private CrewStore(IReadOnlyList<(string Schema, string Uri)> databases)
    {
        Databases = databases;
    }

    /// <summary>Each schema with the URI of its database, which a connection of this process opens with <see cref="SqliteOpenOptions.Uri"/>.</summary>
    public IReadOnlyList<(string Schema, string Uri)> Databases { get; }

    /// <summary>Opens the databases, each with a name of its own so that two stores never share one, and creates their tables.</summary>
    /// <exception cref="SqliteLoadException">SQLite's DLL can't be loaded.</exception>
    /// <exception cref="SqliteException">SQLite refused a database or a table.</exception>
    public static CrewStore Open()
    {
        var id = Guid.NewGuid().ToString("N");
        var store = new CrewStore([.. StoreTables.Schemas.Select(schema => (schema, $"file:/{schema}-{id}?vfs=memdb"))]);
        try
        {
            foreach (var (schema, uri) in store.Databases)
            {
                var writer = SqliteConnection.Open(uri, SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Create | SqliteOpenOptions.Uri);
                store._writers.Add(schema, writer);
                writer.Execute("PRAGMA temp_store = MEMORY");

                // A query holds a shared lock while it reads, for at most its 250 ms, so a write waits for it.
                writer.Execute($"PRAGMA busy_timeout = {(int)BusyWait.TotalMilliseconds}");
                foreach (var table in StoreTables.All.Where(t => t.Schema == schema))
                {
                    writer.Execute(table.Create);
                }
            }
        }
        catch
        {
            store.Dispose();
            throw;
        }

        return store;
    }

    /// <summary>
    /// Replaces every table of <paramref name="rows"/>' schema with its rows, in one transaction that takes the write
    /// lock as it begins, waiting up to <see cref="BusyWait"/> for a reader, so that a reader sees the tables before or
    /// after, never between. Each value is bound, never written into the SQL.
    /// </summary>
    /// <exception cref="SqliteException">SQLite refused a row, or a reader held its lock too long; the tables are left as they were.</exception>
    public void Write(StoreRows rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ObjectDisposedException.ThrowIf(_writers.Count == 0, this);
        var writer = _writers[rows.Schema];
        writer.Execute("BEGIN IMMEDIATE");
        try
        {
            foreach (var table in rows.Tables)
            {
                writer.Execute(table.Clear);
                using var insert = writer.Prepare(table.Insert);
                foreach (var row in rows.Of(table))
                {
                    for (var i = 0; i < row.Length; i++)
                    {
                        insert.Bind(i + 1, row[i]);
                    }

                    while (insert.Step())
                    {
                    }

                    insert.Reset();
                }
            }

            writer.Execute("COMMIT");
        }
        catch
        {
            try
            {
                writer.Execute("ROLLBACK");
            }
            catch (SqliteException)
            {
                // SQLite rolled it back already, as after some errors; the first failure is the one that matters.
            }

            throw;
        }
    }

    /// <summary>
    /// Loads the universe's file, its <paramref name="bytes"/>, into the <c>universe</c> database through its writer, as
    /// <see cref="UniverseFile.Load"/> says, so that the load is the write (docs/universe-store.md "How the App Reads It").
    /// </summary>
    /// <returns>The store of places the file holds.</returns>
    /// <exception cref="InvalidDataException">The file is refused; the tables are left as they were.</exception>
    /// <exception cref="SqliteException">SQLite failed to copy it; the tables are left as they were.</exception>
    /// <exception cref="ObjectDisposedException">The store is closed.</exception>
    public PlaceStore LoadUniverse(byte[] bytes)
    {
        ObjectDisposedException.ThrowIf(_writers.Count == 0, this);
        return UniverseFile.Load(_writers[StoreTables.Universe], bytes);
    }

    public void Dispose()
    {
        foreach (var writer in _writers.Values)
        {
            writer.Dispose();
        }

        _writers.Clear();
    }
}
