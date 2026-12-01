namespace Quartermaster.Voice.Speaking;

/// <summary>The hydrogen at this burn, in minutes; null when there is no reading (<c>HydrogenEndurance</c>).</summary>
public sealed record HydrogenMinutes(DateTimeOffset Time, double? Minutes);

/// <summary>Where the player is: seated as the pilot or not, landed or not, and in the universe with the game running.</summary>
public sealed record FlightState(DateTimeOffset Time, bool Pilot, bool Landed, bool InUniverse);

/// <summary>A tank was refilled, of either fuel, as the recorder confirmed it: a rise of 0.02 or more in all while landed, settled for 5 s.</summary>
public sealed record Refilled(DateTimeOffset Time);

/// <summary>Time passing, so that a callout waiting on a rule's 15 seconds or on the gap between callouts can be due.</summary>
public sealed record CalloutTick(DateTimeOffset Time);

/// <summary>
/// What the tank would hold after the next leg, for one kind of fuel, as fractions: after the median of the route's
/// legs, and after the one that used the most. Below 0 when the tank would run dry.
/// </summary>
public sealed record TripKind(string Kind, double LeftAfterMedian, double LeftAfterMost);

/// <summary>
/// A quantum target set at a named stop, seated as the pilot, with the fuel its route usually takes in this ship
/// (<c>LedgerLegs.Usual</c>, from three legs): one <see cref="TripKind"/> for each kind with a reading now.
/// </summary>
/// <param name="Destination">The target's destination, which a repeat is counted by.</param>
public sealed record TripFuel(DateTimeOffset Time, string Destination, IReadOnlyList<TripKind> Kinds);

/// <summary>
/// What the callouts' rules are fed, each with its time: a case of its own for each kind of input, so that a new one is
/// a compile error until <see cref="Callouts.Take"/> handles it.
/// </summary>
public union CalloutInput(HydrogenMinutes, FlightState, Refilled, CalloutTick, TripFuel)
{
    /// <summary>When the input came.</summary>
    public DateTimeOffset Time => this switch
    {
        HydrogenMinutes hydrogen => hydrogen.Time,
        FlightState flight => flight.Time,
        Refilled refilled => refilled.Time,
        CalloutTick tick => tick.Time,
        TripFuel trip => trip.Time,
    };
}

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
        (10, ClipTable.HydrogenTenMinutes),
        (5, ClipTable.HydrogenFiveMinutes),
        (2, ClipTable.HydrogenTwoMinutes),
    ];

    /// <summary>How long after a destination's callout a target set to it again calls again, without a refill between.</summary>
    public static readonly TimeSpan TripRepeat = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The trip's clips by kind: when a usual leg would run the tank dry, and when only the leg that used the most would.
    /// Keyed by the ledger's <c>FuelKinds</c>, which voice does not reference; a test checks that the keys are those kinds.
    /// </summary>
    public static IReadOnlyDictionary<string, (string NotEnough, string Tight)> TripClips { get; } = new Dictionary<string, (string, string)>(StringComparer.Ordinal)
    {
        ["hydrogen"] = (ClipTable.HydrogenNotEnough, ClipTable.HydrogenTight),
        ["quantum"] = (ClipTable.QuantumNotEnough, ClipTable.QuantumTight),
    };

    private readonly Dictionary<string, DateTimeOffset> _tripsCalled = new(StringComparer.Ordinal);
    private readonly HashSet<string> _tripDue = new(StringComparer.Ordinal);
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
        lock (_gate)
        {
            Action take = input switch
            {
                HydrogenMinutes hydrogen => () => _minutes = hydrogen.Minutes,
                FlightState flight => () => Fly(flight),
                Refilled => () =>
                {
                    Reset();
                    ForgetTrips();
                },
                TripFuel trip => () => Trip(trip),

                // Time passing only: the rules below look at the clock.
                CalloutTick => () => { },
            };
            take();

            Hydrogen(input.Time);
            return Next(input.Time);
        }
    }

    /// <summary>Whether a callout's condition still holds, asked just before it plays.</summary>
    public bool StillDue(string clip)
    {
        lock (_gate)
        {
            if (_tripDue.Contains(clip))
            {
                return _pilot && _inUniverse;
            }

            var index = HydrogenIndex(clip);
            return index >= 0 && Flying && _minutes < HydrogenThresholds[index].Minutes;
        }
    }

    private bool Flying => _pilot && !_landed && _inUniverse;

    /// <summary>Where the player is now; a landing resets the hydrogen's callouts.</summary>
    private void Fly(FlightState flight)
    {
        if (flight.Landed && !_landed)
        {
            Reset();
        }

        (_pilot, _landed, _inUniverse) = (flight.Pilot, flight.Landed, flight.InUniverse);
    }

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

    /// <summary>
    /// Fuel for the trip: when a usual leg would run the tank dry, "not enough"; when only the leg that used the most
    /// would, "tight"; nothing when both leave fuel. Once for each destination, and again only for a target set after a
    /// refill or 10 minutes after its last callout. Only seated as the pilot, in the universe.
    /// </summary>
    private void Trip(TripFuel trip)
    {
        _tripDue.Clear();
        _waiting.RemoveAll(w => IsTripClip(w.Clip));
        if (!_pilot || !_inUniverse)
        {
            return;
        }

        var clips = new List<string>();
        foreach (var kind in trip.Kinds)
        {
            if (!TripClips.TryGetValue(kind.Kind, out var kindClips))
            {
                continue;
            }

            if (kind.LeftAfterMedian < 0)
            {
                clips.Add(kindClips.NotEnough);
            }
            else if (kind.LeftAfterMost < 0)
            {
                clips.Add(kindClips.Tight);
            }
        }

        if (clips.Count == 0 || (_tripsCalled.TryGetValue(trip.Destination, out var called) && trip.Time - called < TripRepeat))
        {
            return;
        }

        // A callout due while silenced counts as played, so that nothing stale plays once the mute ends.
        _tripsCalled[trip.Destination] = trip.Time;
        if (Silent)
        {
            return;
        }

        foreach (var clip in clips)
        {
            _tripDue.Add(clip);
            _waiting.Add((clip, trip.Time));
        }
    }

    /// <summary>A refill makes every destination call again, and drops a trip's callout waiting, since the tank is no longer what it spoke of.</summary>
    private void ForgetTrips()
    {
        _tripsCalled.Clear();
        _tripDue.Clear();
        _waiting.RemoveAll(w => IsTripClip(w.Clip));
    }

    private static bool IsTripClip(string clip) => TripClips.Values.Any(c => c.NotEnough == clip || c.Tight == clip);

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
