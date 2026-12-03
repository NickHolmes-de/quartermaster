using System.Diagnostics;
using System.Runtime.InteropServices;
using Quartermaster.Store.Sqlite;

namespace Quartermaster.Store.Queries;

/// <summary>A column of a query's result: its name as the query gives it, and where it is read from, or null when computed.</summary>
public sealed record QueryColumn(string Name, SqliteColumnOrigin? Origin);

/// <summary>
/// A query's result: its columns, the first rows, each value a <see cref="long"/>, a <see cref="double"/>, a
/// <see cref="string"/> or null, and the count of all its rows.
/// </summary>
public sealed record QueryRows(IReadOnlyList<QueryColumn> Columns, IReadOnlyList<object?[]> Rows, int Count);

/// <summary>A query the connection refused or stopped, with a note from a fixed set, or SQLite's message for a syntax error.</summary>
public sealed class QueryRefusedException : Exception
{
    public QueryRefusedException()
    {
    }

    public QueryRefusedException(string message)
        : base(message)
    {
    }

    public QueryRefusedException(string message, Exception inner)
        : base(message, inner)
    {
    }
}

/// <summary>
/// The connection the LLM's queries run on (ADR 0025 and ADR 0032, and ADR 0027, proposed; the spike of #391): opened read-only on
/// the store's databases, with temporary views over them, and guarded by SQLite's own means, so that a query reads only
/// the views: an authorizer that allows a <c>SELECT</c>, a read of a table only inside a view, and only the functions
/// named; one select, no compound; and a progress handler that stops it after <see cref="MostTime"/>. It registers
/// <c>pooled_rate(profit, hours)</c>, the ledger's pooled rate, the profit over the hours. Not the guards in full: the
/// connection's defensive mode and the rule on a query's own numbers are later tasks'. Not for use by two threads at once.
/// </summary>
public sealed unsafe class QueryConnection : IDisposable
{
    /// <summary>The longest a query runs before it is stopped.</summary>
    public static readonly TimeSpan MostTime = TimeSpan.FromMilliseconds(250);

    /// <summary>The notes a refused query is answered with, besides SQLite's own message for a syntax error.</summary>
    public const string NotAllowed = "not allowed: a query may only select from the views, with the functions their description names";
    public const string TooSlow = "stopped: the query took longer than 250 ms";
    public const string Compound = "not allowed: one select only, with no UNION, INTERSECT, EXCEPT or recursive WITH";

    // SQLite's action codes and answers of the authorizer, and its limits.
    private const int AuthRead = 20;
    private const int AuthSelect = 21;
    private const int AuthFunction = 31;
    private const int Deny = 1;
    private const int LimitCompoundSelect = 4;
    private const int Interrupted = 9;
    private const int AuthFailed = 23;

    private readonly SqliteConnection _connection;
    private readonly Guard _guard;
    private GCHandle _handle;

    private QueryConnection(SqliteConnection connection, Guard guard)
    {
        _connection = connection;
        _guard = guard;
        _handle = GCHandle.Alloc(guard);
        var handle = connection.Handle;
        var data = GCHandle.ToIntPtr(_handle);
        _ = SqliteMethods.Limit(handle, LimitCompoundSelect, 1);
        SqliteMethods.ProgressHandler(handle, 1000, (nint)(delegate* unmanaged<nint, int>)&Progress, data);
        if (SqliteMethods.CreateFunctionV2(handle, "pooled_rate", 2, SqliteMethods.Utf8, 0, 0, (nint)(delegate* unmanaged<nint, int, nint*, void>)&PooledStep, (nint)(delegate* unmanaged<nint, void>)&PooledFinal, 0) is var created and not SqliteMethods.Ok)
        {
            _handle.Free();
            throw SqliteConnection.Failure(handle, created);
        }

        if (SqliteMethods.SetAuthorizer(handle, (nint)(delegate* unmanaged<nint, int, byte*, byte*, byte*, byte*, int>)&Authorize, data) is var authorized and not SqliteMethods.Ok)
        {
            _handle.Free();
            throw SqliteConnection.Failure(handle, authorized);
        }
    }

    /// <summary>
    /// Opens <paramref name="main"/> read-only, attaches each of <paramref name="attached"/> read-only by its schema's
    /// name, creates <paramref name="views"/> as temporary views, and then sets the guards, so that a query sees only
    /// <paramref name="viewNames"/> and calls only <paramref name="functions"/>. Each database is a URI, such as
    /// <c>file:/history?vfs=memdb</c>, that a connection of the writer's holds open. <paramref name="columns"/> are the
    /// tables' columns the views read, as <c>schema.table.column</c>.
    /// </summary>
    /// <exception cref="SqliteException">A database can't be opened or attached, or a view doesn't compile.</exception>
    public static QueryConnection Open(
        string main,
        IReadOnlyList<(string Schema, string Uri)> attached,
        IReadOnlyList<string> views,
        IReadOnlyCollection<string> viewNames,
        IReadOnlyCollection<string> columns,
        IReadOnlyCollection<string> functions)
    {
        ArgumentNullException.ThrowIfNull(attached);
        ArgumentNullException.ThrowIfNull(views);
        var connection = SqliteConnection.Open(main, SqliteOpenOptions.ReadOnly | SqliteOpenOptions.Uri);
        try
        {
            foreach (var (schema, uri) in attached)
            {
                connection.Execute($"ATTACH '{uri.Replace("'", "''", StringComparison.Ordinal)}' AS \"{schema}\"");
            }

            foreach (var view in views)
            {
                connection.Execute(view);
            }

            connection.Execute("PRAGMA query_only = 1");
            return new QueryConnection(connection, new Guard(viewNames, columns, functions));
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Runs one query, and gives its columns, its first <paramref name="mostRows"/> rows and the count of all of them.
    /// </summary>
    /// <exception cref="QueryRefusedException">The query is not allowed, doesn't compile, or took too long.</exception>
    public QueryRows Run(string sql, int mostRows)
    {
        ArgumentNullException.ThrowIfNull(sql);
        _guard.Deadline = Stopwatch.GetTimestamp() + (long)(MostTime.TotalSeconds * Stopwatch.Frequency);
        SqliteStatement statement;
        try
        {
            statement = _connection.Prepare(sql);
        }
        catch (SqliteException e)
        {
            throw Refused(e);
        }

        using (statement)
        {
            var columns = Enumerable.Range(0, statement.ColumnCount)
                .Select(i => new QueryColumn(statement.ColumnName(i), statement.ColumnOrigin(i)))
                .ToList();
            var rows = new List<object?[]>();
            var count = 0;
            try
            {
                while (statement.Step())
                {
                    count++;
                    if (rows.Count < mostRows)
                    {
                        var row = new object?[columns.Count];
                        for (var i = 0; i < columns.Count; i++)
                        {
                            row[i] = statement.Kind(i) switch
                            {
                                SqliteValueKind.WholeNumber => statement.GetInt64(i),
                                SqliteValueKind.Real => statement.GetDouble(i),
                                SqliteValueKind.Null => null,
                                _ => statement.GetText(i),
                            };
                        }

                        rows.Add(row);
                    }
                }
            }
            catch (SqliteException e)
            {
                throw Refused(e);
            }

            return new QueryRows(columns, rows, count);
        }
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (_handle.IsAllocated)
        {
            _handle.Free();
        }
    }

    /// <summary>A failure of SQLite as the note the LLM is given.</summary>
    private static QueryRefusedException Refused(SqliteException e) => e.PrimaryCode switch
    {
        Interrupted => new QueryRefusedException(TooSlow, e),
        AuthFailed => new QueryRefusedException(NotAllowed, e),
        _ when e.Message.Contains("too many terms in compound SELECT", StringComparison.Ordinal) => new QueryRefusedException(Compound, e),
        _ when e.Message.Contains("not authorized", StringComparison.Ordinal) => new QueryRefusedException(NotAllowed, e),
        _ => new QueryRefusedException(e.Message, e),
    };

    /// <summary>What the callbacks read: the views, the functions and the deadline of the query running.</summary>
    private sealed class Guard(IReadOnlyCollection<string> views, IReadOnlyCollection<string> columns, IReadOnlyCollection<string> functions)
    {
        public HashSet<string> Views { get; } = new(views, StringComparer.OrdinalIgnoreCase);

        public HashSet<string> Columns { get; } = new(columns, StringComparer.OrdinalIgnoreCase);

        public HashSet<string> Tables { get; } = new(columns.Select(c => c[..c.LastIndexOf('.')]), StringComparer.OrdinalIgnoreCase);

        public HashSet<string> Functions { get; } = new(functions, StringComparer.OrdinalIgnoreCase);

        public long Deadline { get; set; }

    }

    private static Guard GuardOf(nint data) => (Guard)GCHandle.FromIntPtr(data).Target!;

    /// <summary>
    /// SQLite's authorizer: a <c>SELECT</c>; a read of one of the temporary views' columns; a read of a table's column
    /// only inside one of them, which SQLite names as the innermost view of the access, and only of a column the views
    /// read, so that a common table expression named as a view, which SQLite names the same way, reads nothing the views
    /// don't show; a read of no column, which <c>count(*)</c> over a view makes of its base table with no view named,
    /// only of a table the views read, so that it gives that table's row count and nothing else; a function named;
    /// nothing else.
    /// </summary>
    [UnmanagedCallersOnly]
    private static int Authorize(nint data, int action, byte* third, byte* fourth, byte* database, byte* view)
    {
        try
        {
            var guard = GuardOf(data);
            return action switch
            {
                AuthSelect => 0,
                AuthRead => Text(database) == "temp" ? (Text(third) is { } table && guard.Views.Contains(table) ? 0 : Deny)
                    : Text(fourth) is { Length: 0 } ? (guard.Tables.Contains($"{Text(database)}.{Text(third)}") ? 0 : Deny)
                    : Text(view) is { } inside && guard.Views.Contains(inside) && guard.Columns.Contains($"{Text(database)}.{Text(third)}.{Text(fourth)}") ? 0 : Deny,
                AuthFunction => Text(fourth) is { } name && guard.Functions.Contains(name) ? 0 : Deny,
                _ => Deny,
            };
        }
        catch (Exception)
        {
            return Deny;
        }
    }


    [UnmanagedCallersOnly]
    private static int Progress(nint data)
    {
        try
        {
            return Stopwatch.GetTimestamp() > GuardOf(data).Deadline ? 1 : 0;
        }
        catch (Exception)
        {
            return 1;
        }
    }

    private static string? Text(byte* text) => text is null ? null : Marshal.PtrToStringUTF8((nint)text);

    /// <summary>The pooled rate's sums for one group, in the aggregate's memory SQLite zeroes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct PooledSums
    {
        public double Profit;
        public double Hours;
    }

    /// <summary>Adds a run's profit and hours to its group's sums; a row with either null adds nothing.</summary>
    [UnmanagedCallersOnly]
    private static void PooledStep(nint context, int count, nint* values)
    {
        var sums = (PooledSums*)SqliteMethods.AggregateContext(context, sizeof(PooledSums));
        if (sums is null || count != 2 || SqliteMethods.ValueType(values[0]) == 5 || SqliteMethods.ValueType(values[1]) == 5)
        {
            return;
        }

        sums->Profit += SqliteMethods.ValueDouble(values[0]);
        sums->Hours += SqliteMethods.ValueDouble(values[1]);
    }

    /// <summary>The group's profit over its hours, so that a long run weighs more than a short one; null with no hours.</summary>
    [UnmanagedCallersOnly]
    private static void PooledFinal(nint context)
    {
        var sums = (PooledSums*)SqliteMethods.AggregateContext(context, 0);
        if (sums is null || sums->Hours <= 0)
        {
            SqliteMethods.ResultNull(context);
            return;
        }

        SqliteMethods.ResultDouble(context, sums->Profit / sums->Hours);
    }

}
