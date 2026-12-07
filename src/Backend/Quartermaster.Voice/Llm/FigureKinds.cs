namespace Quartermaster.Voice.Llm;

/// <summary>How <c>measure-llm</c> names a <see cref="FigureKind"/>.</summary>
public static class FigureKinds
{
    /// <summary>The kind's name in a sentence: "fails at \"third\", an ordinal".</summary>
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
