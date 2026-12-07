namespace Quartermaster.Store.Queries;

/// <summary>
/// A query's result: its columns, the first rows, each value a <see cref="long"/>, a <see cref="double"/>, a
/// <see cref="string"/> or null, and the count of all its rows.
/// </summary>
/// <param name="Quartiles">
/// The quartiles (a fraction of 0.25 or 0.75) calls of <c>percentile_cont</c> gave as the query ran, anywhere in it, so
/// that a value of the result can be told to be one; none when null.
/// </param>
/// <param name="TooFew">
/// Whether a call of <c>percentile_cont</c> gave null over at least one value but fewer than
/// <see cref="QueryConnection.LeastForSpread"/>, anywhere in the query.
/// </param>
public sealed record QueryRows(IReadOnlyList<QueryColumn> Columns, IReadOnlyList<object?[]> Rows, int Count, IReadOnlySet<double>? Quartiles = null, bool TooFew = false);
