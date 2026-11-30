namespace Quartermaster.Voice.Speaking;

/// <summary>What the callouts' rules are fed, each with its time: a case of its own for each kind of input.</summary>
public abstract record CalloutInput(DateTimeOffset Time);

/// <summary>The hydrogen at this burn, in minutes; null when there is no reading (<c>HydrogenEndurance</c>).</summary>
public sealed record HydrogenMinutes(DateTimeOffset Time, double? Minutes) : CalloutInput(Time);

/// <summary>Where the player is: seated as the pilot or not, landed or not, and in the universe with the game running.</summary>
public sealed record FlightState(DateTimeOffset Time, bool Pilot, bool Landed, bool InUniverse) : CalloutInput(Time);

/// <summary>The tank was refilled: a rise of 0.02 or more.</summary>
public sealed record Refilled(DateTimeOffset Time) : CalloutInput(Time);

/// <summary>Time passing, so that a callout waiting on a rule's 15 seconds or on the gap between callouts can be due.</summary>
public sealed record CalloutTick(DateTimeOffset Time) : CalloutInput(Time);

/// <summary>
/// The rules of the callouts (docs/voice.md "When the App Speaks Unasked", "The Callouts"): a plain class, fed its
/// input with the time and returning the clips due, so that a test drives each rule with made-up readings and a
/// made-up clock. The LLM is never on this path. At most one callout plays in 30 seconds, whichever it is; one due
/// within that gap waits, and is dropped once it has waited 30 seconds. A callout plays only while the player is in
/// the universe, and nothing is due while the callouts are switched off or muted.
/// </summary>
/// <remarks>
/// Fed on the dispatcher; <see cref="StillDue"/> is asked on the speaker's thread just before a clip plays, so one lock
/// guards the state.
/// </remarks>
public sealed class Callouts
{
    /// <summary>The least time between two callouts, and the longest one waits.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(30);

    /// <summary>How long the hydrogen must stay below a threshold before its callout is due.</summary>
    public static readonly TimeSpan Hold = TimeSpan.FromSeconds(15);

    /// <summary>The hydrogen's thresholds in minutes, most urgent last, each with its clip.</summary>
    public static IReadOnlyList<(double Minutes, string Clip)> HydrogenThresholds { get; } =
    [
        (10, "hydrogen_ten_minutes"),
        (5, "hydrogen_five_minutes"),
        (2, "hydrogen_two_minutes"),
    ];

    private readonly Lock _gate = new();
    private readonly DateTimeOffset?[] _below = new DateTimeOffset?[3];
    private readonly bool[] _played = new bool[3];
    private readonly List<(string Clip, DateTimeOffset Since)> _waiting = [];
    private DateTimeOffset? _lastPlayed;

    private double? _minutes;
    private bool _pilot;
    private bool _landed;
    private bool _inUniverse;
    private bool _enabled = true;
    private bool _muted;

    /// <summary>Whether the callouts are switched on, by the tray's lasting setting.</summary>
    public bool Enabled
    {
        get
        {
            lock (_gate)
            {
                return _enabled;
            }
        }

        set
        {
            lock (_gate)
            {
                _enabled = value;
                _waiting.Clear();
            }
        }
    }

    /// <summary>Whether "mute callouts" holds, in memory only, until "callouts on" or the session's end.</summary>
    public bool Muted
    {
        get
        {
            lock (_gate)
            {
                return _muted;
            }
        }

        set
        {
            lock (_gate)
            {
                _muted = value;
                _waiting.Clear();
            }
        }
    }

    /// <summary>Takes one input, and returns the clips to play now: none, or one.</summary>
    public IReadOnlyList<string> Take(CalloutInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        lock (_gate)
        {
            switch (input)
            {
                case HydrogenMinutes hydrogen:
                    _minutes = hydrogen.Minutes;
                    break;
                case FlightState flight:
                    if (flight.Landed && !_landed)
                    {
                        Reset();
                    }

                    (_pilot, _landed, _inUniverse) = (flight.Pilot, flight.Landed, flight.InUniverse);
                    break;
                case Refilled:
                    Reset();
                    break;
            }

            Hydrogen(input.Time);
            return Next(input.Time);
        }
    }

    /// <summary>Whether a callout's condition still holds, asked just before it plays.</summary>
    public bool StillDue(string clip)
    {
        lock (_gate)
        {
            var index = HydrogenIndex(clip);
            return index >= 0 && Flying && _minutes < HydrogenThresholds[index].Minutes;
        }
    }

    private bool Flying => _pilot && !_landed && _inUniverse;

    private bool Silent => !_enabled || _muted;

    /// <summary>
    /// Hydrogen at this burn: a threshold is due once the minutes left have stayed below it for 15 seconds, and plays
    /// once, until the minutes rise above one and a half times it, the tank is refilled, or the player lands. Of
    /// several due at once, the most urgent plays, and the others count as played.
    /// </summary>
    private void Hydrogen(DateTimeOffset now)
    {
        var flying = Flying && _minutes is not null;
        int? due = null;
        for (var i = 0; i < HydrogenThresholds.Count; i++)
        {
            var threshold = HydrogenThresholds[i].Minutes;
            if (!flying || _minutes >= threshold)
            {
                _below[i] = null;
            }
            else
            {
                _below[i] ??= now;
            }

            if (_minutes > threshold * 1.5)
            {
                _played[i] = false;
            }

            if (_below[i] is { } since && now - since >= Hold && !_played[i])
            {
                due = i;
            }
        }

        if (due is not { } most)
        {
            return;
        }

        for (var i = 0; i <= most; i++)
        {
            if (_below[i] is not null)
            {
                _played[i] = true;
            }
        }

        if (!Silent)
        {
            _waiting.RemoveAll(w => HydrogenIndex(w.Clip) >= 0);
            _waiting.Add((HydrogenThresholds[most].Clip, now));
        }
    }

    /// <summary>The next callout waiting, once the gap since the last has passed; one that waited too long is dropped.</summary>
    private List<string> Next(DateTimeOffset now)
    {
        _waiting.RemoveAll(w => now - w.Since > Gap);
        if (Silent || _waiting.Count == 0 || (_lastPlayed is { } last && now - last < Gap))
        {
            return [];
        }

        var (clip, _) = _waiting[0];
        _waiting.RemoveAt(0);
        _lastPlayed = now;
        return [clip];
    }

    private void Reset()
    {
        Array.Clear(_below);
        Array.Clear(_played);
        _waiting.RemoveAll(w => HydrogenIndex(w.Clip) >= 0);
    }

    private static int HydrogenIndex(string clip)
    {
        for (var i = 0; i < HydrogenThresholds.Count; i++)
        {
            if (HydrogenThresholds[i].Clip == clip)
            {
                return i;
            }
        }

        return -1;
    }
}
