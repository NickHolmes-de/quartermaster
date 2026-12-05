namespace Quartermaster.Store.Queries;

/// <summary>
/// A query the connection refused or stopped, with a note from <see cref="QueryConnection"/>'s fixed set, or SQLite's
/// own message for a syntax error or an unknown name.
/// </summary>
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
