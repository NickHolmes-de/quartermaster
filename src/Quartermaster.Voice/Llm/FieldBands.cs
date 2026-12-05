namespace Quartermaster.Voice.Llm;

/// <summary>
/// One field's bands and their thresholds, in the unit the game-state layer holds the reading in: a share as a fraction,
/// a temperature in °C, a heart rate in beats a minute. A field has a low band, a high band or both, each with its word.
/// Until every threshold the field has is set, it has no band, and is sent with its figure alone.
/// </summary>
/// <param name="LowWord">The low band's word, <c>low</c> or <c>cold</c>; null for a field with no low band.</param>
/// <param name="LowBelow">The reading below which the field is in its low band; null while not yet set.</param>
/// <param name="HighWord">The high band's word, <c>high</c> or <c>hot</c>; null for a field with no high band.</param>
/// <param name="HighAbove">The reading above which the field is in its high band; null while not yet set.</param>
public sealed record FieldBands(string? LowWord = null, double? LowBelow = null, string? HighWord = null, double? HighAbove = null)
{
    /// <summary>Whether the field has a band and every threshold it needs is set.</summary>
    public bool IsSet =>
        (LowWord is not null || HighWord is not null) &&
        (LowWord is null || LowBelow is not null) &&
        (HighWord is null || HighAbove is not null);

    /// <summary>The band of <paramref name="value"/>, unrounded; null while a threshold is not yet set.</summary>
    public string? Of(double value) =>
        !IsSet ? null
            : value < LowBelow ? LowWord
            : value > HighAbove ? HighWord
            : StatusBands.Normal;
}
