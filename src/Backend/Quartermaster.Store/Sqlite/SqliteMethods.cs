using System.Runtime.InteropServices;

namespace Quartermaster.Store.Sqlite;

/// <summary>
/// The calls into SQLite's C API, version <see cref="SqliteLibrary.Version"/> (ADR 0031), source-generated with
/// <c>LibraryImport</c> so that they need no reflection under NativeAOT, and no more of the API than the store and its
/// guards need. <see cref="SqliteLibrary.Load(string)"/> binds the name here to the DLL it has checked, so that no other
/// copy on the search path is ever called. A callback (the authorizer, the progress handler, an aggregate's step and
/// final) is passed as the address of an <c>[UnmanagedCallersOnly]</c> method, as an <see cref="nint"/>.
/// </summary>
internal static partial class SqliteMethods
{
    public const string Library = "sqlite3";

    /// <summary>The primary result codes the app tells apart; an extended code's low byte is its primary one.</summary>
    public const int Ok = 0;
    public const int ReadOnly = 8;
    public const int Row = 100;
    public const int Done = 101;

    /// <summary><c>SQLITE_DESERIALIZE_FREEONCLOSE</c>: SQLite frees the buffer, which came from <see cref="Malloc64"/>.</summary>
    public const uint DeserializeFreeOnClose = 1;

    /// <summary><c>SQLITE_DESERIALIZE_RESIZEABLE</c>: SQLite may grow the buffer with <c>sqlite3_realloc64</c>.</summary>
    public const uint DeserializeResizeable = 2;

    /// <summary><c>SQLITE_UTF8</c>, the text encoding a function is registered for.</summary>
    public const int Utf8 = 1;

    [LibraryImport(Library, EntryPoint = "sqlite3_libversion")]
    public static partial nint LibVersion();

    [LibraryImport(Library, EntryPoint = "sqlite3_open_v2", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int OpenV2(string filename, out nint database, int flags, string? vfs);

    [LibraryImport(Library, EntryPoint = "sqlite3_close_v2")]
    public static partial int CloseV2(nint database);

    [LibraryImport(Library, EntryPoint = "sqlite3_errmsg")]
    public static partial nint ErrorMessage(nint database);

    [LibraryImport(Library, EntryPoint = "sqlite3_extended_errcode")]
    public static partial int ExtendedErrorCode(nint database);

    [LibraryImport(Library, EntryPoint = "sqlite3_errstr")]
    public static partial nint ErrorString(int code);

    /// <summary>Compiles the first statement of <paramref name="sql"/>; <paramref name="tail"/> points past it.</summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_prepare_v2")]
    public static unsafe partial int PrepareV2(nint database, byte* sql, int byteCount, out nint statement, out byte* tail);

    [LibraryImport(Library, EntryPoint = "sqlite3_step")]
    public static partial int Step(nint statement);

    [LibraryImport(Library, EntryPoint = "sqlite3_reset")]
    public static partial int Reset(nint statement);

    [LibraryImport(Library, EntryPoint = "sqlite3_finalize")]
    public static partial int Finalize(nint statement);

    /// <summary>Non-zero when the statement makes no direct change to a database file; a <c>VACUUM</c> is not one.</summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_stmt_readonly")]
    public static partial int StatementReadOnly(nint statement);

    /// <summary>1 for an <c>EXPLAIN</c>, 2 for an <c>EXPLAIN QUERY PLAN</c>, 0 otherwise.</summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_stmt_isexplain")]
    public static partial int StatementIsExplain(nint statement);

    /// <summary><c>SQLITE_TRANSIENT</c>: SQLite copies a bound text before the call returns.</summary>
    public const nint Transient = -1;

    [LibraryImport(Library, EntryPoint = "sqlite3_bind_int64")]
    public static partial int BindInt64(nint statement, int index, long value);

    [LibraryImport(Library, EntryPoint = "sqlite3_bind_double")]
    public static partial int BindDouble(nint statement, int index, double value);

    /// <summary>Binds UTF-8 text of <paramref name="byteCount"/> bytes; <paramref name="destructor"/> is <see cref="Transient"/>.</summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_bind_text")]
    public static unsafe partial int BindText(nint statement, int index, byte* text, int byteCount, nint destructor);

    [LibraryImport(Library, EntryPoint = "sqlite3_bind_null")]
    public static partial int BindNull(nint statement, int index);

    [LibraryImport(Library, EntryPoint = "sqlite3_column_count")]
    public static partial int ColumnCount(nint statement);

    [LibraryImport(Library, EntryPoint = "sqlite3_column_type")]
    public static partial int ColumnType(nint statement, int column);

    [LibraryImport(Library, EntryPoint = "sqlite3_column_int64")]
    public static partial long ColumnInt64(nint statement, int column);

    [LibraryImport(Library, EntryPoint = "sqlite3_column_double")]
    public static partial double ColumnDouble(nint statement, int column);

    /// <summary>The value as UTF-8; <see cref="ColumnBytes"/>, called after it, gives its length.</summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_column_text")]
    public static partial nint ColumnText(nint statement, int column);

    [LibraryImport(Library, EntryPoint = "sqlite3_column_bytes")]
    public static partial int ColumnBytes(nint statement, int column);

    [LibraryImport(Library, EntryPoint = "sqlite3_column_name")]
    public static partial nint ColumnName(nint statement, int column);

    /// <summary>The database (<c>main</c>, <c>temp</c> or an attached one's name) a plain column is read from.</summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_column_database_name")]
    public static partial nint ColumnDatabaseName(nint statement, int column);

    /// <summary>The base table a plain column is read from, through any view; null for a computed column.</summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_column_table_name")]
    public static partial nint ColumnTableName(nint statement, int column);

    /// <summary>The base table's column a plain column is read from; null for a computed column.</summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_column_origin_name")]
    public static partial nint ColumnOriginName(nint statement, int column);

    [LibraryImport(Library, EntryPoint = "sqlite3_malloc64")]
    public static partial nint Malloc64(ulong size);

    [LibraryImport(Library, EntryPoint = "sqlite3_free")]
    public static partial void Free(nint pointer);

    /// <summary>Makes <paramref name="schema"/> the database in <paramref name="data"/>, which <see cref="Malloc64"/> gave.</summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_deserialize", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Deserialize(nint database, string schema, nint data, long size, long bufferSize, uint flags);

    /// <summary>
    /// <c>int (*)(void *userData, int action, const char *, const char *, const char *database, const char *trigger)</c>,
    /// returning <c>SQLITE_OK</c>, <c>SQLITE_DENY</c> or <c>SQLITE_IGNORE</c>.
    /// </summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_set_authorizer")]
    public static partial int SetAuthorizer(nint database, nint callback, nint userData);

    /// <summary>Sets a limit (<c>SQLITE_LIMIT_*</c>) and returns its earlier value; a negative value only reads it.</summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_limit")]
    public static partial int Limit(nint database, int id, int newValue);

    /// <summary><c>int (*)(void *userData)</c>, called every <paramref name="instructions"/>; non-zero interrupts.</summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_progress_handler")]
    public static partial void ProgressHandler(nint database, int instructions, nint callback, nint userData);

    [LibraryImport(Library, EntryPoint = "sqlite3_interrupt")]
    public static partial void Interrupt(nint database);

    /// <summary>
    /// <c>sqlite3_db_config</c> for the options that take an <c>int</c> and an <c>int*</c> (<c>SQLITE_DBCONFIG_DEFENSIVE</c>
    /// and the like). The C function is variadic; on win-x64 a variadic call passes integers and pointers as a fixed one
    /// does, so this fixed signature calls it correctly for those options.
    /// </summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_db_config")]
    public static partial int DbConfig(nint database, int option, int value, nint result);

    /// <summary>
    /// Registers a function. An aggregate passes 0 for <paramref name="function"/>, and for <paramref name="step"/>
    /// <c>void (*)(sqlite3_context *, int argCount, sqlite3_value **)</c> and for <paramref name="final"/>
    /// <c>void (*)(sqlite3_context *)</c>.
    /// </summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_create_function_v2", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int CreateFunctionV2(nint database, string name, int argCount, int textEncoding, nint userData, nint function, nint step, nint final, nint destroy);

    /// <summary>An aggregate's own zeroed memory for one group, the same at each step and at the final call.</summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_aggregate_context")]
    public static partial nint AggregateContext(nint context, int byteCount);

    [LibraryImport(Library, EntryPoint = "sqlite3_user_data")]
    public static partial nint UserData(nint context);

    [LibraryImport(Library, EntryPoint = "sqlite3_value_type")]
    public static partial int ValueType(nint value);

    [LibraryImport(Library, EntryPoint = "sqlite3_value_int64")]
    public static partial long ValueInt64(nint value);

    [LibraryImport(Library, EntryPoint = "sqlite3_value_double")]
    public static partial double ValueDouble(nint value);

    /// <summary>A value's text, as UTF-8 that SQLite owns until the call returns; zero for a null value.</summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_value_text")]
    public static partial nint ValueText(nint value);

    /// <summary>The length in bytes of <see cref="ValueText"/>, called after it.</summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_value_bytes")]
    public static partial int ValueBytes(nint value);

    /// <summary>
    /// Sets the function's result to text, copied by SQLite (<see cref="Transient"/> as <paramref name="destructor"/>);
    /// a length of -1 reads it to its terminator.
    /// </summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_result_text")]
    public static unsafe partial void ResultText(nint context, byte* text, int byteCount, nint destructor);

    [LibraryImport(Library, EntryPoint = "sqlite3_result_int64")]
    public static partial void ResultInt64(nint context, long value);

    [LibraryImport(Library, EntryPoint = "sqlite3_result_double")]
    public static partial void ResultDouble(nint context, double value);

    [LibraryImport(Library, EntryPoint = "sqlite3_result_null")]
    public static partial void ResultNull(nint context);

    /// <summary>Fails the function with <paramref name="message"/>; a length of -1 reads it to its terminator.</summary>
    [LibraryImport(Library, EntryPoint = "sqlite3_result_error", StringMarshalling = StringMarshalling.Utf8)]
    public static partial void ResultError(nint context, string message, int byteCount);
}
