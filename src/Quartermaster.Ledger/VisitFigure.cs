namespace Quartermaster.Ledger;

/// <summary>The visits to a place (docs/ledger-measures.md "Visits"): how many, and the last one's arrival and ship.</summary>
/// <param name="Ship">The ship's class the last visit was made in; null when not known.</param>
public sealed record VisitFigure(int Visits, DateTimeOffset Last, string? Ship);
