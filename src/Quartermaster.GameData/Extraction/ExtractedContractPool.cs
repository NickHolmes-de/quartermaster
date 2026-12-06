namespace Quartermaster.GameData.Extraction;

/// <summary>A blueprint pool a contract gives, and the chance it is given: not that a blueprint of it is.</summary>
/// <param name="Pool">The pool's record's name without its struct.</param>
/// <param name="Chance">Its <c>chance</c>, from 0 to 1.</param>
public sealed record ExtractedContractPool(string Pool, double Chance);
