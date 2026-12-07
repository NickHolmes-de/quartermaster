namespace Quartermaster.Voice.Llm;

/// <summary>
/// The number check as <c>measure-llm</c> runs it on a whole answer (ADR 0038, docs/voice-llm-checking.md "Checking
/// the Answer"): today's date and month, and the values, names and inputs of each <c>query</c> the exchange ran and the
/// store did not refuse, are allowed; every sentence with a number or date no result holds is reported, and none is cut.
/// The background app runs no check: it speaks every sentence.
/// </summary>
public sealed class AnswerCheck
{
    private readonly NumberCheck _check = new();

    /// <summary>A check of an answer given on <paramref name="today"/>, which allows that date and month whole.</summary>
    public AnswerCheck(DateOnly today) => _check.AllowToday(today);

    /// <summary>
    /// Allows what a run of <c>query</c> gives, as its runner chose it (<see cref="StoreQueryRun.Allowed"/>), the names
    /// it sent and the inputs of its SQL; a refused run allows nothing, since its note may quote what the query wrote.
    /// </summary>
    public void Ran(StoreQueryRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (run.Refused is not null)
        {
            return;
        }

        _check.AllowValues(run.Allowed);
        _check.AllowNames(run.Names);
        _check.AllowInputs(new SqlQueryCall(string.Empty, run.Sql));
    }

    /// <summary>
    /// Takes out of each sentence the names the exchange's names' line sent (<see cref="UniverseNames.NamesSent"/>), as
    /// a result's names are, so that a digit in a ship's name said from that line is not read as a figure (#521).
    /// </summary>
    public void Named(IEnumerable<string> names) => _check.AllowNames(names);

    /// <summary>Each sentence that fails the check, in order, with the first number or date of it the check does not allow.</summary>
    public IReadOnlyList<CheckCut> Failures(IEnumerable<string> sentences)
    {
        ArgumentNullException.ThrowIfNull(sentences);
        return [.. sentences
            .Select(sentence => (Sentence: sentence, Failed: _check.FirstFailure(sentence)))
            .Where(s => s.Failed is not null)
            .Select(s => new CheckCut(s.Failed!.Written, s.Failed.Kind, s.Sentence))];
    }
}
