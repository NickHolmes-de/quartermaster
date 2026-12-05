namespace Quartermaster.Store.Sqlite;

/// <summary>How a connection is opened, SQLite's <c>SQLITE_OPEN_*</c> flags.</summary>
[Flags]
public enum SqliteOpenOptions
{
    None = 0,
    ReadOnly = 0x1,
    ReadWrite = 0x2,
    Create = 0x4,

    /// <summary>The name is a URI, such as <c>file:/name?vfs=memdb</c>.</summary>
    Uri = 0x40,
}
