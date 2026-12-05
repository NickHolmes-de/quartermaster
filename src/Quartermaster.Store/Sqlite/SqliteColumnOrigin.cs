namespace Quartermaster.Store.Sqlite;

/// <summary>
/// Where a plain column of a result is read from, through any view (ADR 0031): its database, its base table and that
/// table's column.
/// </summary>
public sealed record SqliteColumnOrigin(string Database, string Table, string Column);
