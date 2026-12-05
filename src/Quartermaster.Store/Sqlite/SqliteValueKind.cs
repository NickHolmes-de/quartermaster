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
