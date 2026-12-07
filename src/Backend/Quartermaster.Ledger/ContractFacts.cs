namespace Quartermaster.Ledger;

/// <summary>A tracked contract: its title and giver as the game names them, and its objectives done and their total.</summary>
public sealed record ContractFacts(string Title, string? Issuer, int? Done, int? Total);
