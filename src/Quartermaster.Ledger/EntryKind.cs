namespace Quartermaster.Ledger;

/// <summary>
/// A kind of entry (docs/ledger-runs.md "The Question"): the entries alike in credit or debit and these fields of their
/// context, a field left out being part of the kind as unknown. The ship, the amount, the time and the place's names
/// are not, so that one answer covers a kind wherever and in whichever ship it comes.
/// </summary>
public readonly record struct EntryKind(bool Credit, string? Seat, string? Role, bool? Landed, string? Armistice, string? Monitored, string? Mode)
{
    public static EntryKind Of(LedgerEntry entry) =>
        new(entry.IsCredit, entry.Context?.Seat, entry.Context?.Role, entry.Context?.Landed, entry.Context?.Armistice, entry.Context?.Monitored, entry.Context?.Mode);

    public static EntryKind Of(LedgerMatch match) =>
        new(match.Credit, match.Seat, match.Role, match.Landed, match.Armistice, match.Monitored, match.Mode);

    /// <summary>The fields a <c>label</c> record for the kind holds.</summary>
    public LedgerMatch ToMatch() =>
        new() { Credit = Credit, Seat = Seat, Role = Role, Landed = Landed, Armistice = Armistice, Monitored = Monitored, Mode = Mode };
}
