namespace Quartermaster.Voice.Llm;

/// <summary>
/// A sentence of an answer that fails the number check: the first number or date of it the check does not allow, as
/// written in it, its kind, and the sentence. Only <c>measure-llm</c> makes one (<see cref="AnswerCheck"/>), whose
/// ledger is made up (docs/voice-llm-checking.md "Checking the Answer", ADR 0038); the background app runs no check.
/// </summary>
public sealed record CheckCut(string Failed, FigureKind Kind, string Sentence);
