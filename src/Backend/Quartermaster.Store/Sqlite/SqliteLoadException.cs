namespace Quartermaster.Store.Sqlite;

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
