namespace Quartermaster.Ledger;

/// <summary>
/// The ship's <c>is_landed</c> as it has held (docs/ledger-legs.md "The Ship's Fuel"). A value counts once it has held
/// for <see cref="Hold"/>, so that the flicker at touchdown is no stop. The first value after the ship was unknown
/// sets the state and is no stop: sitting down in a landed ship arrives nowhere. It knows no clock: the recorder
/// gives it each value with its time, and asks it to confirm with the time now.
/// </summary>
internal sealed class LandingDebounce
{
    /// <summary>How long <c>is_landed</c> must hold before it counts: it flickers for a frame at touchdown.</summary>
    public static readonly TimeSpan Hold = TimeSpan.FromSeconds(2);

    private (bool Value, DateTimeOffset Since)? _candidate;

    /// <summary>The flag as it has held; null while the ship is unknown or its first value has not held yet.</summary>
    public bool? Landed { get; private set; }

    /// <summary>Whether a change waits to hold.</summary>
    public bool IsWaiting => _candidate is not null;

    /// <summary>Takes the flag as the game says it at once, with its time; null when the ship is unknown.</summary>
    public void Observe(bool? value, DateTimeOffset time)
    {
        if (value is not { } known)
        {
            Reset();
        }
        else if (known == Landed)
        {
            _candidate = null;
        }
        else if (_candidate is not { } candidate || candidate.Value != known)
        {
            _candidate = (known, time);
        }
    }

    /// <summary>
    /// Takes a change that has held by <paramref name="now"/>. Returns the time the flag turned when that is a stop,
    /// a departure or an arrival, and null when nothing has held or it was the first value.
    /// </summary>
    public DateTimeOffset? Confirm(DateTimeOffset now)
    {
        if (_candidate is not { } candidate || now - candidate.Since < Hold)
        {
            return null;
        }

        var wasKnown = Landed is not null;
        Landed = candidate.Value;
        _candidate = null;
        return wasKnown ? candidate.Since : null;
    }

    /// <summary>The ship is unknown.</summary>
    public void Reset()
    {
        Landed = null;
        _candidate = null;
    }
}
