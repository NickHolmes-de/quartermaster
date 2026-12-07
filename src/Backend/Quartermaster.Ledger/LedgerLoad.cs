namespace Quartermaster.Ledger;

/// <summary>What a load of the ledger found: the records it could read, and how many it set aside.</summary>
public sealed record LedgerLoad(IReadOnlyList<LedgerRecord> Records, int SetAside);
