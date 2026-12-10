using Mags.Voice.Llm;

namespace Mags.App;

/// <summary>
/// The rows an adapter maps its source into, for the store's tables of one schema (docs/crew-member-store.md "The Tables"): each row its columns'
/// values in the table's order, each a <see cref="long"/>, a <see cref="double"/>, a <see cref="string"/> or null. A table
/// of the schema with no row is still in it, so that writing the rows empties it.
/// </summary>
internal sealed class StoreRows
{
    private readonly Dictionary<StoreTable, List<object?[]>> _rows = [];

    /// <param name="schema">The schema whose every table the rows replace.</param>
    public StoreRows(string schema)
    {
        Schema = schema;
        foreach (var table in StoreTables.All.Where(t => t.Schema == schema))
        {
            _rows.Add(table, []);
        }
    }

    public string Schema { get; }

    /// <summary>The schema's tables, in <see cref="StoreTables.All"/>'s order.</summary>
    public IEnumerable<StoreTable> Tables => _rows.Keys;

    /// <summary>The rows of <paramref name="table"/>.</summary>
    public IReadOnlyList<object?[]> Of(StoreTable table) => _rows[table];

    /// <summary>Adds a row of <paramref name="table"/>, one value for each of its columns.</summary>
    /// <exception cref="ArgumentException">The table is not of this schema, or the row is not one value a column.</exception>
    public void Add(StoreTable table, params object?[] row)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(row);
        if (!_rows.TryGetValue(table, out var rows))
        {
            throw new ArgumentException($"{table.Name} is not a table of {Schema}", nameof(table));
        }

        if (row.Length != table.Columns.Count)
        {
            throw new ArgumentException($"{table.Name} has {table.Columns.Count} columns, not {row.Length}", nameof(row));
        }

        rows.Add(row);
    }
}
