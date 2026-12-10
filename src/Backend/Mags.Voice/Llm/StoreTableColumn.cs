namespace Mags.Voice.Llm;

/// <summary>One column of a table of the store, with its kind (docs/crew-member-query.md "The Views"), kept with the table and not a view's.</summary>
public sealed record StoreTableColumn(string Name, StoreColumn Kind)
{
    /// <summary>
    /// The column's declared type: a key, an amount of aUEC and a count are whole numbers, any other figure a real
    /// number, and a name, a word or a date text.
    /// </summary>
    public string SqlType => Kind switch
    {
        { Kind: StoreKind.Key } => "INTEGER",
        { Kind: StoreKind.Figure, Unit: StoreUnit.Aeuc or StoreUnit.Count } => "INTEGER",
        { Kind: StoreKind.Figure } => "REAL",
        _ => "TEXT",
    };
}
