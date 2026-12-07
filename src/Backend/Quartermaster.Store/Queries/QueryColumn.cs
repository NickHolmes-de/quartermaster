using Quartermaster.Store.Sqlite;

namespace Quartermaster.Store.Queries;

/// <summary>A column of a query's result: its name as the query gives it, and where it is read from, or null when computed.</summary>
public sealed record QueryColumn(string Name, SqliteColumnOrigin? Origin);
