namespace Quartermaster.Voice.Llm;

/// <summary>
/// Where the number check cut an answer: the first number or date of the sentence it does not allow, as written in it,
/// its kind, and the sentence. Only <c>measure-llm</c> receives one, whose ledger is made up
/// (docs/voice-llm-checking.md "Checking the Answer"); the app's path passes no observer, so that no word of an answer
/// leaves the exchange (DATA-19). The app's log gets the kind alone, through <see cref="ExchangeEnding.CutAt"/>.
/// </summary>
public sealed record CheckCut(string Failed, FigureKind Kind, string Sentence);
