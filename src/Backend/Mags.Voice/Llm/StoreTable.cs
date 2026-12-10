namespace Mags.Voice.Llm;

/// <summary>One table of the store, in its schema's own database (docs/crew-member-store.md "The Tables").</summary>
public sealed record StoreTable(string Schema, string Name, IReadOnlyList<StoreTableColumn> Columns)
{
    /// <summary>The SQL that creates it in its schema's database.</summary>
    public string Create => $"CREATE TABLE {Name} ({string.Join(", ", Columns.Select(c => $"{c.Name} {c.SqlType}"))})";

    /// <summary>The SQL that inserts one row, each column a parameter in the columns' order.</summary>
    public string Insert => $"INSERT INTO {Name} VALUES ({string.Join(", ", Columns.Select(_ => "?"))})";

    /// <summary>The SQL that empties it.</summary>
    public string Clear => $"DELETE FROM {Name}";
}
