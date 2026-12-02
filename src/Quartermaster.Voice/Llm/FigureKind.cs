namespace Quartermaster.Voice.Llm;

/// <summary>
/// The kind of a figure the number check read, from how it was read and never from its text, so that the app's log can
/// say what kind of figure cut an answer without a word of the answer (docs/voice.md "Checking the Answer", DATA-19).
/// </summary>
public enum FigureKind
{
    /// <summary>A number in digits: <c>48%</c>, <c>12,400</c>, <c>-3</c>.</summary>
    Digits,

    /// <summary>A run of number words that is neither an ordinal nor a fraction or multiple: "twelve thousand".</summary>
    Words,

    /// <summary>A run of number words holding an ordinal: "third", "twenty-third", "hundredth".</summary>
    Ordinal,

    /// <summary>A run of number words holding a fraction or a multiple: "half", "three quarters", "twice", "a dozen".</summary>
    FractionOrMultiple,

    /// <summary>A date or month in the tools' form, <c>2026-11-28</c> or <c>2026-11</c>.</summary>
    DateOrMonth,
}

/// <summary>The first figure of a sentence the number check does not allow, as written in it, and its kind.</summary>
internal sealed record FailedFigure(string Written, FigureKind Kind);

/// <summary>How the app's log and <c>measure-llm</c> name a <see cref="FigureKind"/>.</summary>
public static class FigureKinds
{
    /// <summary>The kind's name in a sentence: "an answer cut by the number check, at an ordinal".</summary>
    public static string Text(this FigureKind kind) => kind switch
    {
        FigureKind.Digits => "a figure in digits",
        FigureKind.Words => "a number in words",
        FigureKind.Ordinal => "an ordinal",
        FigureKind.FractionOrMultiple => "a fraction or multiple",
        FigureKind.DateOrMonth => "a date or month",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
