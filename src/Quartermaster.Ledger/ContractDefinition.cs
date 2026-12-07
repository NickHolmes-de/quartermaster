namespace Quartermaster.Ledger;

/// <summary>
/// What a contract's definition, such as <c>InterSec_Bounty_Nyx_Hard</c>, says of its giver and its difficulty, derived
/// at each load and never written, so that a better rule recomputes the whole history (ADR 0022 "Which lines become which
/// records", DATA-10).
/// </summary>
public static class ContractDefinition
{
    /// <summary>
    /// The difficulties a definition's part can name, as the game spells them, each with the fixed word the report, the
    /// store and the allow-list give it.
    /// </summary>
    public static IReadOnlyList<(string Part, string Word)> Difficulties { get; } =
    [
        ("VeryEasy", "very_easy"), ("Easy", "easy"), ("Medium", "medium"), ("Hard", "hard"), ("VeryHard", "very_hard"), ("Super", "super"),
    ];

    /// <summary>The giver: the definition's first part, as the game spells it; null for no definition.</summary>
    public static string? Giver(string? definition)
    {
        if (definition is null)
        {
            return null;
        }

        var cut = definition.IndexOf('_', StringComparison.Ordinal);
        var giver = cut < 0 ? definition : definition[..cut];
        return giver.Length == 0 ? null : giver;
    }

    /// <summary>
    /// The difficulty, as its fixed word: from the last of the definition's parts after the first that is one of
    /// <see cref="Difficulties"/>; null for none.
    /// </summary>
    public static string? Difficulty(string? definition)
    {
        if (definition is null)
        {
            return null;
        }

        var parts = definition.Split('_');
        for (var index = parts.Length - 1; index > 0; index--)
        {
            foreach (var (part, word) in Difficulties)
            {
                if (string.Equals(parts[index], part, StringComparison.Ordinal))
                {
                    return word;
                }
            }
        }

        return null;
    }
}
