using System.Runtime.InteropServices;
using System.Text;

namespace Quartermaster.Store.Sqlite;

/// <summary>
/// One connection to a SQLite database, through the pinned DLL (ADR 0031), which it loads on its first use. Not for
/// use by two threads at once.
/// </summary>
public sealed class SqliteConnection : IDisposable
{
    /// <summary><see cref="Prepare"/>'s messages for SQL with no statement and with more than one.</summary>
    internal const string NoStatement = "The SQL holds no statement";
    internal const string MoreThanOneStatement = "The SQL holds more than one statement";

    private nint _handle;

    private SqliteConnection(nint handle)
    {
        _handle = handle;
    }

    /// <summary>The connection's <c>sqlite3*</c>, for the store's guards.</summary>
    /// <exception cref="ObjectDisposedException">The connection is closed.</exception>
    internal nint Handle
    {
        get
        {
            ObjectDisposedException.ThrowIf(_handle == 0, this);
            return _handle;
        }
    }

    /// <summary>
    /// Opens <paramref name="name"/>: a file's path, <c>:memory:</c>, or with <see cref="SqliteOpenOptions.Uri"/> a URI
    /// such as <c>file:/name?vfs=memdb</c>, which every connection of the process that names it shares.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="options"/> is not one SQLite defines: read-only, read-write,
    /// or read-write and create, each with or without <see cref="SqliteOpenOptions.Uri"/>.</exception>
    /// <exception cref="SqliteLoadException">SQLite's DLL can't be loaded.</exception>
    /// <exception cref="SqliteException">SQLite refused to open it.</exception>
    public static SqliteConnection Open(string name, SqliteOpenOptions options)
    {
        if ((options & ~SqliteOpenOptions.Uri) is not (SqliteOpenOptions.ReadOnly or SqliteOpenOptions.ReadWrite or (SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Create)))
        {
            throw new ArgumentException($"SQLite defines no open with {options}", nameof(options));
        }

        SqliteLibrary.Load();
        var result = SqliteMethods.OpenV2(name, out var handle, (int)options, null);
        if (result == SqliteMethods.Ok)
        {
            return new SqliteConnection(handle);
        }

        // A failed open may still have made a handle, which holds the message and must be closed.
        var message = handle == 0 ? ErrorString(result) : ErrorMessage(handle);
        if (handle != 0)
        {
            result = SqliteMethods.ExtendedErrorCode(handle);
            _ = SqliteMethods.CloseV2(handle);
        }

        throw new SqliteException(result, $"SQLite can't open the database: {message}");
    }

    /// <summary>
    /// Compiles <paramref name="sql"/>, which must be one statement, so that nothing after a first one is ever skipped
    /// unseen.
    /// </summary>
    /// <exception cref="SqliteException">It doesn't compile, is empty, or holds more than one statement.</exception>
    public unsafe SqliteStatement Prepare(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var bytes = Encoding.UTF8.GetBytes(sql);
        fixed (byte* start = bytes)
        {
            var handle = Handle;
            var result = SqliteMethods.PrepareV2(handle, start, bytes.Length, out var statement, out var tail);
            if (result != SqliteMethods.Ok)
            {
                throw Failure(handle, result);
            }

            if (statement == 0)
            {
                throw new SqliteException(NoStatement);
            }

            // What follows the first statement may be only blanks and comments, which compile to no statement.
            var rest = bytes.Length - (int)(tail - start);
            if (rest > 0)
            {
                result = SqliteMethods.PrepareV2(handle, tail, rest, out var next, out _);
                if (result != SqliteMethods.Ok || next != 0)
                {
                    _ = SqliteMethods.Finalize(next);
                    _ = SqliteMethods.Finalize(statement);
                    throw new SqliteException(MoreThanOneStatement);
                }
            }

            return new SqliteStatement(handle, statement);
        }
    }

    /// <summary>Runs one statement to its end, discarding any rows.</summary>
    /// <exception cref="SqliteException">It doesn't compile, or fails as it runs.</exception>
    public void Execute(string sql)
    {
        using var statement = Prepare(sql);
        while (statement.Step())
        {
        }
    }

    /// <summary>
    /// Makes the connection's <c>main</c> database the one in <paramref name="database"/>, a database file's bytes, as
    /// a copy in memory, so that the file can be replaced while the connection reads. A file in WAL mode is read as one
    /// in rollback mode, since the copy in memory has no WAL; a file's WAL not yet checkpointed is not read.
    /// </summary>
    /// <exception cref="SqliteException">SQLite refused it.</exception>
    public void Deserialize(ReadOnlySpan<byte> database) => Deserialize("main", database);

    /// <summary>
    /// Makes the connection's database <paramref name="schema"/>, <c>main</c> or one attached, the one in
    /// <paramref name="database"/>, as <see cref="Deserialize(ReadOnlySpan{byte})"/> does for <c>main</c>. A database
    /// attached for it is freed when it is detached.
    /// </summary>
    /// <exception cref="SqliteException">SQLite refused it, as for a schema the connection lacks.</exception>
    public unsafe void Deserialize(string schema, ReadOnlySpan<byte> database)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var handle = Handle;

        // SQLite frees the buffer when the connection closes, or at once if this fails, so it comes from SQLite.
        var buffer = SqliteMethods.Malloc64((ulong)Math.Max(database.Length, 1));
        if (buffer == 0)
        {
            throw new SqliteException("SQLite has no memory for the database");
        }

        var copy = new Span<byte>((void*)buffer, database.Length);
        database.CopyTo(copy);

        // The header's file format versions, bytes 18 and 19: 2 is WAL, which the copy can't open, and 1 is rollback.
        if (copy.Length > 19 && copy[18] == 2 && copy[19] == 2)
        {
            copy[18] = 1;
            copy[19] = 1;
        }

        var result = SqliteMethods.Deserialize(handle, schema, buffer, database.Length, database.Length,
            SqliteMethods.DeserializeFreeOnClose | SqliteMethods.DeserializeResizeable);
        if (result != SqliteMethods.Ok)
        {
            throw Failure(handle, result);
        }
    }

    /// <summary>Closes the connection; statements not yet disposed are closed with it, once they are.</summary>
    public void Dispose()
    {
        if (_handle != 0)
        {
            _ = SqliteMethods.CloseV2(_handle);
            _handle = 0;
        }
    }

    /// <summary>
    /// The last error of the <c>sqlite3*</c> <paramref name="handle"/>, as an exception carrying its extended code. A
    /// statement passes its own copy of the handle, which SQLite keeps alive until the statement is finalized.
    /// </summary>
    internal static SqliteException Failure(nint handle, int result)
    {
        var code = SqliteMethods.ExtendedErrorCode(handle);
        return new SqliteException(code != 0 ? code : result, ErrorMessage(handle));
    }

    private static string ErrorMessage(nint handle) => Marshal.PtrToStringUTF8(SqliteMethods.ErrorMessage(handle)) ?? string.Empty;

    private static string ErrorString(int code) => Marshal.PtrToStringUTF8(SqliteMethods.ErrorString(code)) ?? string.Empty;
}
