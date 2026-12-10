namespace Mags.Store.Queries;

/// <summary>
/// The words that say which way a figure went, beside a figure given as a positive one (docs/crew-member-query.md "The Views",
/// docs/voice-llm-readings.md "A Money Figure's Sign"), so that the LLM never has to keep a minus sign. Each is worked out
/// by the code from the unrounded figure.
/// </summary>
public static class Outcomes
{
    /// <summary>A money figure above 0.</summary>
    public const string Profit = "profit";

    /// <summary>A money figure below 0.</summary>
    public const string Loss = "loss";

    /// <summary>A money figure of exactly 0.</summary>
    public const string Even = "even";

    /// <summary>A reputation a contract gives.</summary>
    public const string Gain = "gain";

    /// <summary>A contract that gives no reputation.</summary>
    public const string None = "none";

    /// <summary>The word for a money figure: <see cref="Profit"/>, <see cref="Loss"/> or <see cref="Even"/> at exactly 0.</summary>
    public static string Of(double figure) => figure > 0 ? Profit : figure < 0 ? Loss : Even;

    /// <summary>
    /// The word for a reputation a contract gives: <see cref="Gain"/>, <see cref="Loss"/> where it takes reputation away,
    /// or <see cref="None"/>; null where the amount is calculated or not known.
    /// </summary>
    public static string? OfReputation(long? reputation) => reputation switch
    {
        null => null,
        > 0 => Gain,
        < 0 => Loss,
        _ => None,
    };

    /// <summary>A figure given beside its word: positive, or null for none.</summary>
    public static double? Positive(double? figure) => figure is { } value ? Math.Abs(value) : null;

    /// <summary>A whole figure given beside its word: positive, or null for none.</summary>
    public static long? Positive(long? figure) => figure is { } value ? Math.Abs(value) : null;
}
