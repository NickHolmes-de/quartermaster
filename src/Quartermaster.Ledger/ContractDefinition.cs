namespace Quartermaster.Ledger;

/// <summary>
/// What a contract's definition, such as <c>InterSec_Bounty_Nyx_Hard</c>, says of its giver and its difficulty, derived
/// at each load and never written, so that a better rule recomputes the whole history (ADR 0022 "Which lines become which
/// records", DATA-10).
/// </summary>
public static class ContractDefinition
{
    /// <summary>The difficulties a definition's part can name, as the game spells them.</summary>
    public static IReadOnlyList<string> Difficulties { get; } = ["VeryEasy", "Easy", "Medium", "Hard", "VeryHard", "Super"];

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
    /// The difficulty: the last of the definition's parts after the first that is one of <see cref="Difficulties"/>;
    /// null for none.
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
            foreach (var difficulty in Difficulties)
            {
                if (string.Equals(parts[index], difficulty, StringComparison.Ordinal))
                {
                    return difficulty;
                }
            }
        }

        return null;
    }
}
