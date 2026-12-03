using System.Runtime.InteropServices;

namespace Quartermaster.Store.Sqlite;

/// <summary>A value's kind, SQLite's fundamental datatypes.</summary>
public enum SqliteValueKind
{
    WholeNumber = 1,
    Real = 2,
    Text = 3,
    Blob = 4,
    Null = 5,
}

/// <summary>
/// Where a plain column of a result is read from, through any view (ADR 0031): its database, its base table and that
/// table's column.
/// </summary>
public sealed record SqliteColumnOrigin(string Database, string Table, string Column);

/// <summary>One compiled statement of a <see cref="SqliteConnection"/>, stepped through its rows.</summary>
public sealed class SqliteStatement : IDisposable
{
    // The connection's sqlite3*, which SQLite keeps alive until this statement is finalized, even past the connection's
    // close, so that a failure still reads its error.
    private readonly nint _database;
    private nint _handle;

    internal SqliteStatement(nint database, nint handle)
    {
        _database = database;
        _handle = handle;
    }

    private nint Handle
    {
        get
        {
            ObjectDisposedException.ThrowIf(_handle == 0, this);
            return _handle;
        }
    }

    /// <summary>The columns of each row.</summary>
    public int ColumnCount => SqliteMethods.ColumnCount(Handle);

    /// <summary>Moves to the next row: true when there is one, false when the statement is done.</summary>
    /// <exception cref="SqliteException">The statement failed, such as a write on a read-only connection.</exception>
    public bool Step()
    {
        var result = SqliteMethods.Step(Handle);
        return result switch
        {
            SqliteMethods.Row => true,
            SqliteMethods.Done => false,
            _ => throw SqliteConnection.Failure(_database, result),
        };
    }

    /// <summary>Whether the statement makes no direct change to a database file, as SQLite judges it.</summary>
    public bool IsReadOnly => SqliteMethods.StatementReadOnly(Handle) != 0;

    /// <summary>Whether the statement is an <c>EXPLAIN</c> or an <c>EXPLAIN QUERY PLAN</c>.</summary>
    public bool IsExplain => SqliteMethods.StatementIsExplain(Handle) != 0;

    /// <summary>Sets the statement back to its start, to run it again; what is bound stays bound.</summary>
    public void Reset() => _ = SqliteMethods.Reset(Handle);

    /// <summary>
    /// Binds <paramref name="value"/> to the parameter at <paramref name="index"/>, counted from 1: null, a whole number
    /// (<see cref="long"/> or <see cref="int"/>), a real number or a text, so that a value is never written into the
    /// SQL.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="value"/> is of another type.</exception>
    /// <exception cref="SqliteException">SQLite refused it, as for an index past the parameters.</exception>
    public void Bind(int index, object? value)
    {
        var handle = Handle;
        var result = value switch
        {
            null => SqliteMethods.BindNull(handle, index),
            long whole => SqliteMethods.BindInt64(handle, index, whole),
            int whole => SqliteMethods.BindInt64(handle, index, whole),
            double real => SqliteMethods.BindDouble(handle, index, real),
            string text => BindText(handle, index, text),
            _ => throw new ArgumentException($"SQLite binds no {value.GetType().Name}", nameof(value)),
        };
        if (result != SqliteMethods.Ok)
        {
            throw SqliteConnection.Failure(_database, result);
        }
    }

    private static unsafe int BindText(nint handle, int index, string text)
    {
        // An empty array would pin as a null pointer, which SQLite binds as null, so an empty text points at a byte of
        // its own with a length of 0.
        var bytes = System.Text.Encoding.UTF8.GetBytes(text);
        var length = bytes.Length;
        fixed (byte* start = length == 0 ? new byte[1] : bytes)
        {
            // SQLite copies the text, so the array may go once the call returns.
            return SqliteMethods.BindText(handle, index, start, length, SqliteMethods.Transient);
        }
    }

    /// <summary>A column's name, as the statement gives it (its alias, if any).</summary>
    public string ColumnName(int column) => Marshal.PtrToStringUTF8(SqliteMethods.ColumnName(Handle, column)) ?? string.Empty;

    /// <summary>Where a column is read from, or null for a computed column, which has no origin.</summary>
    public SqliteColumnOrigin? ColumnOrigin(int column)
    {
        var table = Marshal.PtrToStringUTF8(SqliteMethods.ColumnTableName(Handle, column));
        var origin = Marshal.PtrToStringUTF8(SqliteMethods.ColumnOriginName(Handle, column));
        var database = Marshal.PtrToStringUTF8(SqliteMethods.ColumnDatabaseName(Handle, column));
        return table is null || origin is null || database is null ? null : new SqliteColumnOrigin(database, table, origin);
    }

    /// <summary>The kind of the current row's value in a column.</summary>
    public SqliteValueKind Kind(int column) => (SqliteValueKind)SqliteMethods.ColumnType(Handle, column);

    /// <summary>The current row's value as a whole number, SQLite converting it if it is another kind.</summary>
    public long GetInt64(int column) => SqliteMethods.ColumnInt64(Handle, column);

    /// <summary>The current row's value as a real number, SQLite converting it if it is another kind.</summary>
    public double GetDouble(int column) => SqliteMethods.ColumnDouble(Handle, column);

    /// <summary>The current row's value as text, or null when it is null.</summary>
    public string? GetText(int column)
    {
        var text = SqliteMethods.ColumnText(Handle, column);
        return text == 0 ? null : Marshal.PtrToStringUTF8(text, SqliteMethods.ColumnBytes(Handle, column));
    }

    /// <summary>Finalizes the statement.</summary>
    public void Dispose()
    {
        if (_handle != 0)
        {
            _ = SqliteMethods.Finalize(_handle);
            _handle = 0;
        }
    }
}
