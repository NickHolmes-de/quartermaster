namespace Quartermaster.Voice.Llm;

/// <summary>
/// Where the number check cut an answer: the first number or date of the sentence it does not allow, as written in it,
/// and the sentence. Only <c>measure-llm</c> receives one, whose ledger is made up (docs/voice.md "Checking the
/// Answer"); the app's path passes no observer, so that no word of an answer leaves the exchange (DATA-19).
/// </summary>
public sealed record CheckCut(string Failed, string Sentence);
