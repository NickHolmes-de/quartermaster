namespace Quartermaster.Voice.Llm;

/// <summary>The kind of a table's column, and a figure's unit.</summary>
public sealed record StoreColumn(StoreKind Kind, StoreUnit Unit = StoreUnit.None);
