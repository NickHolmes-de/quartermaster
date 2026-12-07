namespace Quartermaster.Voice.Llm;

/// <summary>
/// One field of the player's or the ship's state: its figure, rounded as it is to be spoken, and its band
/// (docs/voice-llm-readings.md "The Bands"). A field the layer holds no value for has the band <c>unknown</c> and no
/// figure; one whose thresholds are not yet set has its figure and no band; one that is a state, such as
/// <c>breathable</c>, has its band and no figure.
/// </summary>
public sealed record StatusField(string? Figure, string? Band)
{
    /// <summary>A field the app can't read, said as not known, never as well.</summary>
    public static StatusField Unknown { get; } = new(null, StatusBands.Unknown);

    /// <summary>The field for <paramref name="value"/>: its figure and its band, or <see cref="Unknown"/> with no value.</summary>
    public static StatusField Of(double? value, Func<double, string> figure, FieldBands? bands = null) =>
        value is { } read ? new(figure(read), bands?.Of(read)) : Unknown;

    /// <summary>A state as its band, with no figure: <c>yes</c> or <c>no</c>, or <see cref="Unknown"/> with none.</summary>
    public static StatusField State(string? state) => state is null ? Unknown : new(null, state);
}
