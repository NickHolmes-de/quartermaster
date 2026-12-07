namespace Quartermaster.GameData.Extraction;

/// <summary>A blueprint a pool holds (docs/universe-store.md "Blueprints"), without its weight.</summary>
/// <param name="Pool">The pool's record's name without its struct.</param>
/// <param name="Blueprint">The blueprint's record's name without its struct.</param>
public sealed record ExtractedPoolEntry(string Pool, string Blueprint);
