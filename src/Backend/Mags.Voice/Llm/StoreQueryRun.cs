namespace Mags.Voice.Llm;

/// <summary>
/// One run of <c>query</c>: its result as the allow-list's JSON, the names in it and the values whose numbers the
/// number check allows, the note it was refused with, or null, and how long it ran on the PC.
/// </summary>
/// <param name="Allowed">
/// The values of the rows sent that the number check reads for numbers and dates, and the count: never a column's name,
/// which the query wrote, never a name, and never a computed value equal to a number the query wrote (docs/crew-member-query.md).
/// </param>
public sealed record StoreQueryRun(string Sql, ReadOnlyMemory<byte> Json, IReadOnlyList<string> Names, IReadOnlyList<string> Allowed, string? Refused, TimeSpan Took);
