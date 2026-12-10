using System.Diagnostics;
using System.Runtime.InteropServices;
using Mags.Store.Sqlite;

namespace Mags.Store.Queries;

/// <summary>
/// The connection the LLM's queries run on (docs/crew-member-query.md "The Query" and "The Views"), guarded by SQLite's own means so that a
/// query reads only the views and can't write, reach a file or run for long:
/// <list type="bullet">
/// <item>opened read-only on the store's databases, which the app writes through connections of its own, with
/// <c>query_only</c>, defensive mode, extensions not loadable, the schema not trusted and temporary storage in memory;</item>
/// <item>one statement of at most <see cref="MostLength"/> bytes, which SQLite judges read-only and not an <c>EXPLAIN</c>;</item>
/// <item>an authorizer that allows a <c>SELECT</c>, a table's column only inside a view and only one the views read, a
/// read of no column only of a table the views read, and only the functions named, never those of <see cref="NeverFunctions"/>;</item>
/// <item>limits on its columns and its expressions' depth, and one select, with no compound;</item>
/// <item>a progress handler that stops it after <see cref="MostTime"/>.</item>
/// </list>
/// It registers the money aggregates over a profit given as a positive figure with its word (docs/crew-member-query.md "The Views"):
/// <c>pooled_rate(profit, outcome, hours)</c>, the ledger's pooled rate, <c>net_auec(profit, outcome)</c> and
/// <c>net_outcome(profit, outcome)</c>; and <c>percentile_cont(x, p)</c> in place
/// of SQLite's, which gives null under <see cref="LeastForSpread"/> values, the ledger's least count for a spread. Not
/// for use by two threads at once.
/// </summary>
public sealed unsafe class QueryConnection : IDisposable
{
    /// <summary>The longest a query runs before it is stopped.</summary>
    public static readonly TimeSpan MostTime = TimeSpan.FromMilliseconds(250);

    /// <summary>The longest a query's text may be, in UTF-8 bytes.</summary>
    public const int MostLength = 2048;

    /// <summary>
    /// The fewest values <c>percentile_cont</c> gives a figure over, the ledger's least count for a spread
    /// (docs/ledger-measures.md "aUEC per Hour"), so that a query gives no quartile the books would not.
    /// </summary>
    public const int LeastForSpread = 4;

    /// <summary>The message a call of <c>percentile_cont</c> fails with that SQLite's own would refuse too.</summary>
    public const string PercentileMisused = "percentile_cont(x, p) takes a number x and the same fraction p from 0 to 1 in every row";

    /// <summary>
    /// The message <c>pooled_rate</c>, <c>net_auec</c> and <c>net_outcome</c> fail with when the word is not an outcome, so
    /// that a profit is never pooled with another column's word, nor a loss taken as a profit.
    /// </summary>
    public const string OutcomeMisused = "the second argument must be the figure's own outcome: profit, loss or even";

    /// <summary>The most columns a query's result, or one of its selects, may have.</summary>
    public const int MostColumns = 32;

    /// <summary>The deepest an expression of a query may nest.</summary>
    public const int MostDepth = 32;

    /// <summary>The notes a refused query is answered with, besides SQLite's own message for a syntax error or an unknown name.</summary>
    public const string NotAllowed = "not allowed: a query may only select from the views, with the functions their description names";
    public const string TooSlow = "stopped: the query took longer than 250 ms";
    public const string Compound = "not allowed: one select only, with no UNION, INTERSECT, EXCEPT or recursive WITH";
    public const string TooLong = "not allowed: a query is at most 2048 bytes";
    public const string TooLarge = "not allowed: a query has at most 32 columns, and expressions at most 32 deep";
    public const string OneStatement = "not allowed: one statement only";
    public const string NoStatement = "not allowed: the query holds no statement";
    public const string Failed = "failed: SQLite could not run the query";

    /// <summary>
    /// The functions a query may never call, whatever list it is opened with: <c>percentile</c>, whose percentage from 0
    /// to 100 a model could mistake for a fraction, and <c>percentile_disc</c> (docs/crew-member-query.md); the table-valued
    /// <c>json_each</c> and <c>json_tree</c>; <c>load_extension</c>; and, by <see cref="NeverPrefix"/>, the
    /// <c>pragma_</c> functions.
    /// </summary>
    public static IReadOnlyList<string> NeverFunctions { get; } = ["percentile", "percentile_disc", "json_each", "json_tree", "load_extension"];

    /// <summary>The prefix of the <c>pragma_</c> functions, which name the columns no view holds.</summary>
    public const string NeverPrefix = "pragma_";

    // SQLite's action codes and answers of the authorizer.
    private const int AuthRead = 20;
    private const int AuthSelect = 21;
    private const int AuthFunction = 31;
    private const int Deny = 1;

    // SQLite's limits (SQLITE_LIMIT_*). Not SQLITE_LIMIT_COLUMN, which binds the store's schema too, so that a wide
    // table the writer adds would fail every query: the result's columns are counted after the statement is prepared.
    private const int LimitSqlLength = 1;
    private const int LimitExpressionDepth = 3;
    private const int LimitCompoundSelect = 4;

    // SQLite's primary result codes the notes tell apart.
    private const int Error = 1;
    private const int Interrupted = 9;
    private const int TooBig = 18;
    private const int AuthFailed = 23;

    // SQLite's db_config options (SQLITE_DBCONFIG_*).
    internal const int ConfigLoadExtension = 1005;
    internal const int ConfigDefensive = 1010;
    internal const int ConfigTrustedSchema = 1017;

    // SQLITE_DETERMINISTIC and SQLITE_INNOCUOUS, so that pooled_rate may be used in a view with the schema not trusted.
    private const int Deterministic = 0x800;
    private const int Innocuous = 0x200000;

    private readonly SqliteConnection _connection;
    private readonly Guard _guard;
    private readonly List<GCHandle> _functions = [];
    private GCHandle _handle;

    private QueryConnection(SqliteConnection connection, Guard guard, IReadOnlyList<QueryFunction> scalars)
    {
        _connection = connection;
        _guard = guard;
        var handle = connection.Handle;
        foreach (var scalar in scalars)
        {
            var function = GCHandle.Alloc(scalar);
            _functions.Add(function);
            if (SqliteMethods.CreateFunctionV2(handle, scalar.Name, scalar.Arguments, SqliteMethods.Utf8 | Deterministic | Innocuous, GCHandle.ToIntPtr(function), (nint)(delegate* unmanaged<nint, int, nint*, void>)&Scalar, 0, 0, 0) is var made and not SqliteMethods.Ok)
            {
                FreeFunctions();
                throw SqliteConnection.Failure(handle, made);
            }
        }

        SetLimit(handle, LimitSqlLength, MostLength);
        SetLimit(handle, LimitExpressionDepth, MostDepth);
        SetLimit(handle, LimitCompoundSelect, 1);
        _handle = GCHandle.Alloc(guard);
        var data = GCHandle.ToIntPtr(_handle);
        SqliteMethods.ProgressHandler(handle, 1000, (nint)(delegate* unmanaged<nint, int>)&Progress, data);
        foreach (var (name, arguments, final) in new (string, int, nint)[]
        {
            ("pooled_rate", 3, (nint)(delegate* unmanaged<nint, void>)&PooledFinal),
            ("net_auec", 2, (nint)(delegate* unmanaged<nint, void>)&NetFinal),
            ("net_outcome", 2, (nint)(delegate* unmanaged<nint, void>)&OutcomeFinal),
        })
        {
            if (SqliteMethods.CreateFunctionV2(handle, name, arguments, SqliteMethods.Utf8 | Deterministic | Innocuous, 0, 0, (nint)(delegate* unmanaged<nint, int, nint*, void>)&PooledStep, final, 0) is var created and not SqliteMethods.Ok)
            {
                _handle.Free();
                FreeFunctions();
                throw SqliteConnection.Failure(handle, created);
            }
        }

        // Registered over SQLite's own, which then no query of this connection can reach.
        if (SqliteMethods.CreateFunctionV2(handle, "percentile_cont", 2, SqliteMethods.Utf8 | Deterministic | Innocuous, data, 0, (nint)(delegate* unmanaged<nint, int, nint*, void>)&PercentileStep, (nint)(delegate* unmanaged<nint, void>)&PercentileFinal, 0) is var percentile and not SqliteMethods.Ok)
        {
            _handle.Free();
            FreeFunctions();
            throw SqliteConnection.Failure(handle, percentile);
        }

        if (SqliteMethods.SetAuthorizer(handle, (nint)(delegate* unmanaged<nint, int, byte*, byte*, byte*, byte*, int>)&Authorize, data) is var authorized and not SqliteMethods.Ok)
        {
            _handle.Free();
            FreeFunctions();
            throw SqliteConnection.Failure(handle, authorized);
        }
    }

    private void FreeFunctions()
    {
        foreach (var function in _functions)
        {
            function.Free();
        }

        _functions.Clear();
    }

    /// <summary>
    /// Opens <paramref name="main"/> read-only with its settings, attaches each of <paramref name="attached"/> read-only
    /// by its schema's name, creates <paramref name="views"/> as temporary views, and then sets the guards, so that a
    /// query sees only <paramref name="viewNames"/> and calls only <paramref name="functions"/>. Each database is a URI,
    /// such as <c>file:/history?vfs=memdb</c>, that a connection of the writer's holds open. <paramref name="columns"/>
    /// are the tables' columns the views read, as <c>schema.table.column</c>.
    /// </summary>
    /// <param name="scalars">
    /// Scalar functions of the caller's own, registered as the guards are set and allowed beside
    /// <paramref name="functions"/>; none when null.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="functions"/> or <paramref name="scalars"/> names one a query may never call.</exception>
    /// <exception cref="SqliteException">A database can't be opened or attached, a view doesn't compile, or a setting
    /// didn't hold.</exception>
    public static QueryConnection Open(
        string main,
        IReadOnlyList<(string Schema, string Uri)> attached,
        IReadOnlyList<string> views,
        IReadOnlyCollection<string> viewNames,
        IReadOnlyCollection<string> columns,
        IReadOnlyCollection<string> functions,
        IReadOnlyList<QueryFunction>? scalars = null)
    {
        ArgumentNullException.ThrowIfNull(attached);
        ArgumentNullException.ThrowIfNull(views);
        ArgumentNullException.ThrowIfNull(functions);
        scalars ??= [];
        if (functions.FirstOrDefault(IsNever) is { } never)
        {
            throw new ArgumentException($"A query may never call {never}", nameof(functions));
        }

        if (scalars.Select(s => s.Name).FirstOrDefault(IsNever) is { } neverScalar)
        {
            throw new ArgumentException($"A query may never call {neverScalar}", nameof(scalars));
        }

        var connection = SqliteConnection.Open(main, SqliteOpenOptions.ReadOnly | SqliteOpenOptions.Uri);
        try
        {
            // Set before anything is attached or compiled, so that nothing runs without them.
            var handle = connection.Handle;
            SetConfig(handle, ConfigDefensive, 1);
            SetConfig(handle, ConfigLoadExtension, 0);
            SetConfig(handle, ConfigTrustedSchema, 0);
            connection.Execute("PRAGMA temp_store = MEMORY");
            foreach (var (schema, uri) in attached)
            {
                connection.Execute($"ATTACH '{uri.Replace("'", "''", StringComparison.Ordinal)}' AS \"{schema.Replace("\"", "\"\"", StringComparison.Ordinal)}\"");
            }

            foreach (var view in views)
            {
                connection.Execute(view);
            }

            connection.Execute("PRAGMA query_only = 1");
            var tempStore = Pragma(connection, "temp_store");
            var queryOnly = Pragma(connection, "query_only");
            if (tempStore != 2 || queryOnly != 1)
            {
                throw new SqliteException($"The reader's settings didn't hold: temp_store {tempStore}, query_only {queryOnly}");
            }

            return new QueryConnection(connection, new Guard(viewNames, columns, [.. functions, .. scalars.Select(s => s.Name)]), scalars)
            {
                TempStore = tempStore,
                QueryOnly = queryOnly,
                NameFunctions = new HashSet<string>(scalars.Where(s => s.GivesName).Select(s => s.Name), StringComparer.OrdinalIgnoreCase),
            };
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>The scalar functions it was opened with that give a name from the store (<see cref="QueryFunction.GivesName"/>), by name, case ignored as SQLite ignores it.</summary>
    public IReadOnlySet<string> NameFunctions { get; private init; } = new HashSet<string>();

    /// <summary>The connection's <c>temp_store</c> as read back when it was opened: 2 is memory.</summary>
    internal long TempStore { get; private init; }

    /// <summary>The connection's <c>query_only</c> as read back when it was opened: 1 is on.</summary>
    internal long QueryOnly { get; private init; }

    /// <summary>One of the connection's <c>db_config</c> settings (<c>SQLITE_DBCONFIG_*</c>), read, for the tests.</summary>
    internal int Config(int option)
    {
        int value;
        _ = SqliteMethods.DbConfig(_connection.Handle, option, -1, (nint)(&value));
        return value;
    }

    /// <summary>
    /// Runs one query, and gives its columns, its first <paramref name="mostRows"/> rows and the count of all of them.
    /// </summary>
    /// <exception cref="QueryRefusedException">The query is not allowed, doesn't compile, or took too long.</exception>
    public QueryRows Run(string sql, int mostRows)
    {
        ArgumentNullException.ThrowIfNull(sql);
        _guard.Deadline = Stopwatch.GetTimestamp() + (long)(MostTime.TotalSeconds * Stopwatch.Frequency);
        _guard.Quartiles = [];
        _guard.TooFew = false;
        SqliteStatement statement;
        try
        {
            statement = _connection.Prepare(sql);
        }
        catch (SqliteException e)
        {
            throw Refused(e, preparing: true);
        }

        using (statement)
        {
            // SQLite's own judgement, beside the authorizer, which a VACUUM, say, never consults.
            if (!statement.IsReadOnly || statement.IsExplain)
            {
                throw new QueryRefusedException(NotAllowed);
            }

            if (statement.ColumnCount > MostColumns)
            {
                throw new QueryRefusedException(TooLarge);
            }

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
                throw Refused(e, preparing: false);
            }

            return new QueryRows(columns, rows, count, _guard.Quartiles.Count > 0 ? new HashSet<double>(_guard.Quartiles) : null, _guard.TooFew);
        }
    }

    public void Dispose()
    {
        _connection.Dispose();
        if (_handle.IsAllocated)
        {
            _handle.Free();
        }

        FreeFunctions();
    }

    private static bool IsNever(string function) =>
        NeverFunctions.Contains(function, StringComparer.OrdinalIgnoreCase) || function.StartsWith(NeverPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A failure of SQLite as the note the LLM is given: a fixed one, or SQLite's own message for a plain error, a
    /// syntax error or an unknown name, which names only what the query wrote. A refusal of the authorizer names the
    /// column refused, so it is always the fixed note. A value too big while <paramref name="preparing"/> is the query's
    /// text; once it runs, it is a value the query built, which gets <see cref="Failed"/>.
    /// </summary>
    private static QueryRefusedException Refused(SqliteException e, bool preparing) => e switch
    {
        { ResultCode: 0, Message: SqliteConnection.MoreThanOneStatement } => new QueryRefusedException(OneStatement, e),
        { ResultCode: 0, Message: SqliteConnection.NoStatement } => new QueryRefusedException(NoStatement, e),
        { PrimaryCode: Interrupted } => new QueryRefusedException(TooSlow, e),
        { PrimaryCode: AuthFailed } => new QueryRefusedException(NotAllowed, e),
        { PrimaryCode: TooBig } when preparing => new QueryRefusedException(TooLong, e),
        { PrimaryCode: TooBig } => new QueryRefusedException(Failed, e),
        { PrimaryCode: Error } when e.Message.Contains("not authorized", StringComparison.Ordinal) => new QueryRefusedException(NotAllowed, e),
        { PrimaryCode: Error } when e.Message.Contains("too many terms in compound SELECT", StringComparison.Ordinal) => new QueryRefusedException(Compound, e),
        { PrimaryCode: Error } when e.Message.Contains("Expression tree is too large", StringComparison.Ordinal) => new QueryRefusedException(TooLarge, e),
        { PrimaryCode: Error } => new QueryRefusedException(e.Message, e),
        _ => new QueryRefusedException(Failed, e),
    };

    /// <summary>Sets a limit, and checks it holds.</summary>
    private static void SetLimit(nint handle, int id, int value)
    {
        _ = SqliteMethods.Limit(handle, id, value);
        if (SqliteMethods.Limit(handle, id, -1) != value)
        {
            throw new SqliteException($"SQLite's limit {id} didn't hold at {value}");
        }
    }

    /// <summary>Sets a <c>db_config</c> setting, and checks it holds, as SQLite reports it back.</summary>
    private static void SetConfig(nint handle, int option, int value)
    {
        int now;
        if (SqliteMethods.DbConfig(handle, option, value, (nint)(&now)) is var result and not SqliteMethods.Ok)
        {
            throw SqliteConnection.Failure(handle, result);
        }

        if (now != value)
        {
            throw new SqliteException($"SQLite's setting {option} didn't hold at {value}");
        }
    }

    private static long Pragma(SqliteConnection connection, string name)
    {
        using var statement = connection.Prepare($"PRAGMA {name}");
        return statement.Step() ? statement.GetInt64(0) : -1;
    }

    /// <summary>What the callbacks read: the views, the columns they read, the functions and the deadline of the query running.</summary>
    private sealed class Guard(IReadOnlyCollection<string> views, IReadOnlyCollection<string> columns, IReadOnlyCollection<string> functions)
    {
        public HashSet<string> Views { get; } = new(views, StringComparer.OrdinalIgnoreCase);

        public HashSet<string> Columns { get; } = new(columns, StringComparer.OrdinalIgnoreCase);

        public HashSet<string> Tables { get; } = new(columns.Select(c => c[..c.LastIndexOf('.')]), StringComparer.OrdinalIgnoreCase);

        public HashSet<string> Functions { get; } = new(functions, StringComparer.OrdinalIgnoreCase);

        public long Deadline { get; set; }

        /// <summary>The quartiles <c>percentile_cont</c> gave in the query running.</summary>
        public HashSet<double> Quartiles { get; set; } = [];

        /// <summary>Whether <c>percentile_cont</c> gave null over too few values in the query running.</summary>
        public bool TooFew { get; set; }
    }

    private static Guard GuardOf(nint data) => (Guard)GCHandle.FromIntPtr(data).Target!;

    /// <summary>
    /// SQLite's authorizer: a <c>SELECT</c>; a read of one of the temporary views' columns; a read of a table's column
    /// only inside one of them, which SQLite names as the innermost view of the access, and only of a column the views
    /// read, so that a common table expression named as a view, which SQLite names the same way, reads nothing the views
    /// don't show; a read of no column, which <c>count(*)</c> over a view makes of its base table with no view named,
    /// only of a table the views read, so that it gives that table's row count and nothing else; a function named and
    /// not one of <see cref="NeverFunctions"/>; nothing else, so that every write, <c>ATTACH</c>, <c>PRAGMA</c>, change
    /// of the schema, transaction, recursive query and virtual table no view reads is refused.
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
                AuthFunction => Text(fourth) is { } name && guard.Functions.Contains(name) && !IsNever(name) ? 0 : Deny,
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

    /// <summary>
    /// Calls a <see cref="QueryFunction"/>, the one its registration's user data holds, with its arguments read as
    /// numbers, text or null, and sets its result; an exception fails the query with a message of no detail.
    /// </summary>
    [UnmanagedCallersOnly]
    private static void Scalar(nint context, int count, nint* values)
    {
        try
        {
            var function = (QueryFunction)GCHandle.FromIntPtr(SqliteMethods.UserData(context)).Target!;
            var arguments = new object?[count];
            for (var i = 0; i < count; i++)
            {
                arguments[i] = (SqliteValueKind)SqliteMethods.ValueType(values[i]) switch
                {
                    SqliteValueKind.WholeNumber => SqliteMethods.ValueInt64(values[i]),
                    SqliteValueKind.Real => SqliteMethods.ValueDouble(values[i]),
                    SqliteValueKind.Null => null,
                    _ => ValueText(values[i]),
                };
            }

            switch (function.Body(arguments))
            {
                case null:
                    SqliteMethods.ResultNull(context);
                    break;
                case long whole:
                    SqliteMethods.ResultInt64(context, whole);
                    break;
                case int whole:
                    SqliteMethods.ResultInt64(context, whole);
                    break;
                case double real:
                    SqliteMethods.ResultDouble(context, real);
                    break;
                case string value:
                    // One byte more than the text, so that an empty string still has a pointer, which SQLite reads as '' and not null.
                    var bytes = new byte[System.Text.Encoding.UTF8.GetByteCount(value) + 1];
                    var length = System.Text.Encoding.UTF8.GetBytes(value, bytes);
                    fixed (byte* text = bytes)
                    {
                        SqliteMethods.ResultText(context, text, length, SqliteMethods.Transient);
                    }

                    break;
                default:
                    SqliteMethods.ResultError(context, "the function failed", -1);
                    break;
            }
        }
        catch (Exception)
        {
            SqliteMethods.ResultError(context, "the function failed", -1);
        }
    }

    private static string ValueText(nint value)
    {
        var text = SqliteMethods.ValueText(value);
        return text == 0 ? string.Empty : Marshal.PtrToStringUTF8(text, SqliteMethods.ValueBytes(value));
    }

    /// <summary>The sums of one group of the money aggregates, in the aggregate's memory SQLite zeroes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct PooledSums
    {
        /// <summary>The profits with their signs again, a loss below 0.</summary>
        public double Profit;
        public double Hours;

        /// <summary>Whether a row was added, so that a group with none gives null.</summary>
        public int Rows;
    }

    /// <summary>
    /// Adds a row's profit, given as a positive figure, with its sign again from its word (docs/crew-member-query.md "The Views": <see
    /// cref="Outcomes.Loss"/> below 0), and for <c>pooled_rate(profit, outcome, hours)</c> its hours, to its group's
    /// sums; a row with any argument null adds nothing.
    /// </summary>
    [UnmanagedCallersOnly]
    private static void PooledStep(nint context, int count, nint* values)
    {
        var sums = (PooledSums*)SqliteMethods.AggregateContext(context, sizeof(PooledSums));
        if (sums is null || count is not (2 or 3))
        {
            return;
        }

        for (var i = 0; i < count; i++)
        {
            if (SqliteMethods.ValueType(values[i]) == (int)SqliteValueKind.Null)
            {
                return;
            }
        }

        var sign = SignOf(values[1]);
        if (sign == 0)
        {
            SqliteMethods.ResultError(context, OutcomeMisused, -1);
            return;
        }

        sums->Profit += sign * Math.Abs(SqliteMethods.ValueDouble(values[0]));
        sums->Hours += count == 3 ? SqliteMethods.ValueDouble(values[2]) : 0;
        sums->Rows = 1;
    }

    /// <summary>
    /// -1 for <see cref="Outcomes.Loss"/>, 1 for <see cref="Outcomes.Profit"/> or <see cref="Outcomes.Even"/>, and 0 for
    /// any other value, read from SQLite's bytes without a string.
    /// </summary>
    private static int SignOf(nint value)
    {
        var text = (byte*)SqliteMethods.ValueText(value);
        if (text is null)
        {
            return 0;
        }

        var word = new ReadOnlySpan<byte>(text, SqliteMethods.ValueBytes(value));
        return word.SequenceEqual("loss"u8) ? -1
            : word.SequenceEqual("profit"u8) || word.SequenceEqual("even"u8) ? 1
            : 0;
    }

    /// <summary>
    /// The group's profit over its hours, as <c>LedgerMeasures</c> pools a group's rate, so that a long run weighs more
    /// than a short one, as a positive figure, whose word <c>net_outcome</c> gives; null with no hours.
    /// </summary>
    [UnmanagedCallersOnly]
    private static void PooledFinal(nint context)
    {
        var sums = (PooledSums*)SqliteMethods.AggregateContext(context, 0);
        if (sums is null || sums->Hours <= 0)
        {
            SqliteMethods.ResultNull(context);
            return;
        }

        SqliteMethods.ResultDouble(context, Math.Abs(sums->Profit / sums->Hours));
    }

    /// <summary>The group's net profit as a positive figure, whose word <c>net_outcome</c> gives; null with no row.</summary>
    [UnmanagedCallersOnly]
    private static void NetFinal(nint context)
    {
        var sums = (PooledSums*)SqliteMethods.AggregateContext(context, 0);
        if (sums is null || sums->Rows == 0)
        {
            SqliteMethods.ResultNull(context);
            return;
        }

        SqliteMethods.ResultDouble(context, Math.Abs(sums->Profit));
    }

    /// <summary>The word for the group's net profit (<see cref="Outcomes.Of"/>); null with no row.</summary>
    [UnmanagedCallersOnly]
    private static void OutcomeFinal(nint context)
    {
        var sums = (PooledSums*)SqliteMethods.AggregateContext(context, 0);
        if (sums is null || sums->Rows == 0)
        {
            SqliteMethods.ResultNull(context);
            return;
        }

        var word = System.Text.Encoding.UTF8.GetBytes(Outcomes.Of(sums->Profit));
        fixed (byte* text = word)
        {
            SqliteMethods.ResultText(context, text, word.Length, SqliteMethods.Transient);
        }
    }

    /// <summary>One group's values for <c>percentile_cont</c>, held by a handle in the aggregate's memory until its final call.</summary>
    private sealed class PercentileValues
    {
        public List<double> Values { get; } = [];

        public double? Fraction { get; set; }

        public bool Misused { get; set; }
    }

    /// <summary>
    /// Keeps a row's value for its group, a null left out as SQLite's own leaves it; a value that is not a finite number,
    /// or a fraction outside 0 to 1 or not the same in every row, fails the query in the final call. It is no window
    /// function, so that <c>OVER</c> gets SQLite's own error.
    /// </summary>
    [UnmanagedCallersOnly]
    private static void PercentileStep(nint context, int count, nint* values)
    {
        try
        {
            var memory = (nint*)SqliteMethods.AggregateContext(context, sizeof(nint));
            if (memory is null || count != 2)
            {
                SqliteMethods.ResultError(context, PercentileMisused, -1);
                return;
            }

            if (*memory == 0)
            {
                *memory = GCHandle.ToIntPtr(GCHandle.Alloc(new PercentileValues()));
            }

            var group = (PercentileValues)GCHandle.FromIntPtr(*memory).Target!;
            var fraction = (SqliteValueKind)SqliteMethods.ValueType(values[1]) is SqliteValueKind.WholeNumber or SqliteValueKind.Real
                ? SqliteMethods.ValueDouble(values[1])
                : double.NaN;
            if (fraction is not (>= 0 and <= 1) || (group.Fraction is { } first && first != fraction))
            {
                group.Misused = true;
                return;
            }

            group.Fraction = fraction;
            switch ((SqliteValueKind)SqliteMethods.ValueType(values[0]))
            {
                case SqliteValueKind.Null:
                    break;
                case SqliteValueKind.WholeNumber or SqliteValueKind.Real when double.IsFinite(SqliteMethods.ValueDouble(values[0])):
                    group.Values.Add(SqliteMethods.ValueDouble(values[0]));
                    break;
                default:
                    group.Misused = true;
                    break;
            }
        }
        catch (Exception)
        {
            SqliteMethods.ResultError(context, PercentileMisused, -1);
        }
    }

    /// <summary>
    /// The group's value at the fraction, interpolated between the two values either side of it in order, as SQLite's
    /// own <c>percentile_cont</c> and the ledger's quartiles interpolate; null under <see cref="LeastForSpread"/>
    /// values, so that no spread is given the books would not give, which marks the query's
    /// <see cref="QueryRows.TooFew"/> when it had any. A quartile given marks its <see cref="QueryRows.Quartiles"/>.
    /// </summary>
    [UnmanagedCallersOnly]
    private static void PercentileFinal(nint context)
    {
        try
        {
            var memory = (nint*)SqliteMethods.AggregateContext(context, 0);
            if (memory is null || *memory == 0)
            {
                SqliteMethods.ResultNull(context);
                return;
            }

            var handle = GCHandle.FromIntPtr(*memory);
            var group = (PercentileValues)handle.Target!;
            handle.Free();
            *memory = 0;
            if (group.Misused)
            {
                SqliteMethods.ResultError(context, PercentileMisused, -1);
                return;
            }

            if (group.Values.Count < LeastForSpread || group.Fraction is not { } fraction)
            {
                if (group.Values.Count > 0)
                {
                    GuardOf(SqliteMethods.UserData(context)).TooFew = true;
                }

                SqliteMethods.ResultNull(context);
                return;
            }

            group.Values.Sort();
            var at = fraction * (group.Values.Count - 1);
            var below = (int)Math.Floor(at);
            var above = Math.Min(below + 1, group.Values.Count - 1);
            var value = group.Values[below] + ((group.Values[above] - group.Values[below]) * (at - below));
            if (fraction is 0.25 or 0.75)
            {
                GuardOf(SqliteMethods.UserData(context)).Quartiles.Add(value);
            }

            SqliteMethods.ResultDouble(context, value);
        }
        catch (Exception)
        {
            SqliteMethods.ResultError(context, PercentileMisused, -1);
        }
    }
}
