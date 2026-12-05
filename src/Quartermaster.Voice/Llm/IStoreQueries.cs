namespace Quartermaster.Voice.Llm;

/// <summary>
/// Runs the LLM's <c>query</c> (ADR 0025): the app's over the crew member's store, made fresh first, and
/// <c>measure-llm</c>'s over a made-up one.
/// </summary>
public interface IStoreQueries
{
    /// <summary>
    /// Runs the SQL, and gives its result or the error the LLM is answered with: a refusal of the guards, or
    /// <see cref="StoreQueryTool.NoStore"/> when the store can't be read.
    /// </summary>
    Task<StoreQueryRun> RunAsync(string sql, CancellationToken cancellation);
}
