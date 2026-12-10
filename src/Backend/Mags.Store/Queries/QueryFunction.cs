namespace Mags.Store.Queries;

/// <summary>
/// A scalar function a query may call besides the connection's own, registered as deterministic and innocuous, so it
/// must give the same value for the same arguments within one statement, all that SQLite relies on for a query on a
/// connection that can create no index or generated column, though it may read state that changes between queries: its
/// <paramref name="Body"/> takes the arguments, each a <see cref="long"/>, a <see cref="double"/>, a <see cref="string"/>
/// or null, and gives one of those or an <see cref="int"/>. An exception it throws, or a value of another type, fails
/// the query with no message of its own.
/// </summary>
/// <param name="GivesName">
/// Whether it gives a name from the store, such as a place's as the charts have it, so that a computed column that is
/// one call of it leaves a query as a name (docs/crew-member-query.md "The Query"); false for one that gives a figure.
/// </param>
public sealed record QueryFunction(string Name, int Arguments, Func<object?[], object?> Body, bool GivesName = false);
