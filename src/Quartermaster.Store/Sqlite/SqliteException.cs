namespace Quartermaster.Store.Sqlite;

/// <summary>A call into SQLite failed, with its result code and SQLite's message.</summary>
public sealed class SqliteException : Exception
{
    public SqliteException()
    {
    }

    public SqliteException(string message)
        : base(message)
    {
    }

    public SqliteException(string message, Exception inner)
        : base(message, inner)
    {
    }

    public SqliteException(int resultCode, string message)
        : base(message)
    {
        ResultCode = resultCode;
    }

    /// <summary>SQLite's extended result code, such as <c>SQLITE_READONLY</c>'s 8.</summary>
    public int ResultCode { get; }

    /// <summary>The primary result code, the extended code's low byte.</summary>
    public int PrimaryCode => ResultCode & 0xFF;
}

/// <summary>SQLite's DLL is missing, can't be read, or is not the one pinned (DEV-13), so it is not loaded.</summary>
public sealed class SqliteLoadException : Exception
{
    public SqliteLoadException()
    {
    }

    public SqliteLoadException(string message)
        : base(message)
    {
    }

    public SqliteLoadException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
