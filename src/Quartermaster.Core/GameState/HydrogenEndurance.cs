namespace Quartermaster.GameState;

/// <summary>
/// The derived reading "hydrogen at this burn": the minutes of hydrogen left, the hydrogen now over its fall per
/// minute (docs/voice.md "Hydrogen at This Burn"), so that the voice, and later the overlay and the Stream Deck, take
/// the same reading. The fall is measured over the last 3 minutes of flight from the times the reading crossed its
/// steps of 0.01 of the tank: with fewer than two steps crossed, or less than 60 seconds between the first and the
/// last, there is no reading. It starts again at a refill (a rise of 0.02 or more) and whenever the caller says so: a
/// landing, a change of ship, the stream going down, or leaving the seat.
/// </summary>
public sealed class HydrogenEndurance
{
    /// <summary>The window the fall is measured over.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(3);

    /// <summary>The least time between the first and the last step for a reading.</summary>
    public static readonly TimeSpan ShortestSpan = TimeSpan.FromSeconds(60);

    /// <summary>A rise of this much or more is a refill.</summary>
    public const double Refill = 0.02;

    private readonly List<(DateTimeOffset Time, double Fraction)> _steps = [];

    /// <summary>The hydrogen now, as a fraction of the tank; null with none.</summary>
    public double? Now { get; private set; }

    /// <summary>
    /// Takes the reading's new value. A rise of <see cref="Refill"/> or more starts the measuring again, and is
    /// reported, so that a callout's repeat is reset.
    /// </summary>
    /// <returns>True when the value was a refill.</returns>
    public bool Take(double fraction, DateTimeOffset time)
    {
        var refilled = Now is { } before && fraction - before >= Refill;
        if (refilled)
        {
            _steps.Clear();
        }

        if (Now != fraction)
        {
            _steps.Add((time, fraction));
        }

        Now = fraction;
        return refilled;
    }

    /// <summary>Starts the measuring again, keeping no step; the next value is the first.</summary>
    public void Reset()
    {
        _steps.Clear();
        Now = null;
    }

    /// <summary>The minutes of hydrogen left at the current burn, at <paramref name="now"/>; null when there is no reading.</summary>
    public double? MinutesLeft(DateTimeOffset now)
    {
        _steps.RemoveAll(step => now - step.Time > Window);
        if (_steps.Count < 2 || Now is not { } left)
        {
            return null;
        }

        var (firstTime, firstFraction) = _steps[0];
        var (lastTime, lastFraction) = _steps[^1];
        var span = lastTime - firstTime;
        var fall = firstFraction - lastFraction;
        if (span < ShortestSpan || fall <= 0)
        {
            return null;
        }

        return left / (fall / span.TotalMinutes);
    }
}
