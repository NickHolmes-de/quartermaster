namespace Quartermaster.Ledger;

/// <summary>
/// Watches one fuel for a refill (docs/ledger-legs.md "The Ship's Fuel"): while landed, a rise of
/// <see cref="Rise"/> or more in all, between readings made with the power on, that has not risen for
/// <see cref="Settle"/>. A reading that comes back as the power does is no refill. It knows no clock: the recorder
/// gives it each reading with its time, and asks it to confirm with the time now.
/// </summary>
internal sealed class RefillWatch
{
    /// <summary>How long a fuel must not rise before a refill is taken as over.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(5);

    /// <summary>The smallest total rise of a fuel, as a fraction of the tank, that is a refill.</summary>
    public const double Rise = 0.02;

    /// <summary>
    /// How much of a step a rise may fall short of and still count, since a <c>float</c> that rose by 0.02 is a
    /// hair less in a double.
    /// </summary>
    private const double RiseTolerance = 1e-3;

    private double? _previous;
    private bool _previousPowered;
    private double _latest;
    private bool _rising;
    private double _from;
    private DateTimeOffset _lastRise;

    /// <summary>Whether a rise waits to settle.</summary>
    public bool IsWaiting => _rising;

    /// <summary>
    /// Takes a reading of the fuel, or null when it turned unknown, with whether the ship is landed, as the flag has
    /// held, and whether its power is on.
    /// </summary>
    public void Observe(Sample? reading, bool landed, bool powered)
    {
        if (reading is not { } now)
        {
            Reset();
            return;
        }

        if (!landed)
        {
            _rising = false;
        }
        else if (_previous is { } previous && _previousPowered && powered && now.Number > previous)
        {
            if (!_rising)
            {
                _rising = true;
                _from = previous;
            }

            _lastRise = now.Time;
        }

        _previous = now.Number;
        _previousPowered = powered;
        _latest = now.Number;
    }

    /// <summary>
    /// Ends a rise that has settled by <paramref name="now"/>. Returns the time of its last rise when it was a
    /// refill, and null when nothing has settled or the rise was too small.
    /// </summary>
    public DateTimeOffset? Confirm(DateTimeOffset now)
    {
        if (!_rising || now - _lastRise < Settle)
        {
            return null;
        }

        _rising = false;
        return _latest - _from >= Rise * (1 - RiseTolerance) ? _lastRise : null;
    }

    /// <summary>The fuel is unknown, so the next reading starts afresh.</summary>
    public void Reset()
    {
        _previous = null;
        _previousPowered = false;
        _rising = false;
    }
}
