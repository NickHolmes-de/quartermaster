using System.Globalization;
using Quartermaster.Calendar;
using Quartermaster.GameState;

namespace Quartermaster.Ledger;

/// <summary>What spoils a leg (docs/ledger.md "What Spoils a Leg"), in the order the reasons are checked.</summary>
public enum LegSpoiler
{
    RefilledOnTheWay,
    CutShort,
    NotWatched,
    ShipChanged,
    AsCrew,
    Unnamed,
}

/// <summary>What spoils a leg, in words, kept here once for the report and the LLM's tools alike.</summary>
public static class LegSpoilers
{
    extension(LegSpoiler reason)
    {
        /// <summary>The reason as the report and the tools' results say it: <c>refilled on the way</c>.</summary>
        public string Words => reason switch
        {
            LegSpoiler.RefilledOnTheWay => "refilled on the way",
            LegSpoiler.CutShort => "cut short",
            LegSpoiler.NotWatched => "not watched",
            LegSpoiler.ShipChanged => "ship changed",
            LegSpoiler.AsCrew => "flown as crew",
            LegSpoiler.Unnamed => "a stop with no name",

            // Only a value cast from a number no member has reaches here (CS8524); it throws rather than borrow a reason's words.
            _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Not a reason a leg is spoiled"),
        };
    }
}

/// <summary>One end of a leg: a stop's departure or arrival.</summary>
/// <param name="Name">The stop's name, as the game writes it; null when it has none (docs/ledger.md "A Stop's Name").</param>
/// <param name="Hydrogen">The hydrogen in the tank, as a fraction; null with no reading.</param>
/// <param name="Quantum">The quantum fuel in the tank, as a fraction; null with no reading.</param>
public sealed record LegEnd(DateTimeOffset Time, string? Name, double? Hydrogen, double? Quantum);

/// <summary>A leg that counts: one ship, piloted, between two named stops, watched and not refilled on the way.</summary>
/// <param name="Ship">The ship's class.</param>
/// <param name="From">The departure's stop.</param>
/// <param name="To">The arrival's stop.</param>
/// <param name="Version">The game's version it was flown on, as <c>4.10</c>; null when the record names none.</param>
/// <param name="Hydrogen">The hydrogen it used, as a fraction of the tank; null with no reading at either end.</param>
/// <param name="Quantum">The quantum fuel it used, the same way.</param>
internal sealed record CountedLeg(string Ship, string From, string To, string? Version, LegEnd Departure, LegEnd Arrival, double? Hydrogen, double? Quantum)
{
    /// <summary>The fuel of one kind it used, as a fraction of the tank; null with no reading.</summary>
    public double? Used(FuelKind kind) => kind == FuelKind.Hydrogen ? Hydrogen : Quantum;
}

/// <summary>A leg that is in no route's figure, for <paramref name="Reason"/>.</summary>
/// <param name="Ship">The ship's class at the departure; null when it was not known.</param>
/// <param name="Version">The game's version it was flown on, as <c>4.10</c>; null when the record names none.</param>
/// <param name="Arrival">The next stop's arrival; null for a leg cut short.</param>
/// <param name="Hydrogen">The hydrogen it used, as a fraction of the tank; null with no reading at either end.</param>
/// <param name="Quantum">The quantum fuel it used, the same way.</param>
public sealed record SpoiledLeg(LegSpoiler Reason, string? Ship, string? Version, LegEnd Departure, LegEnd? Arrival, double? Hydrogen, double? Quantum)
{
    /// <summary>The fuel of one kind it used, as a fraction of the tank; null with no reading.</summary>
    public double? Used(FuelKind kind) => kind == FuelKind.Hydrogen ? Hydrogen : Quantum;
}

/// <summary>A leg: travel from one stop to the next (docs/ledger.md "How a Leg Is Made"), that counts or is spoiled.</summary>
public union Leg(CountedLeg, SpoiledLeg)
{
    /// <summary>The ship's class at the departure; null when it was not known.</summary>
    public string? Ship => this switch
    {
        CountedLeg counted => counted.Ship,
        SpoiledLeg spoiled => spoiled.Ship,
    };

    /// <summary>The game's version it was flown on, as <c>4.10</c>; null when the record names none.</summary>
    public string? Version => this switch
    {
        CountedLeg counted => counted.Version,
        SpoiledLeg spoiled => spoiled.Version,
    };

    public LegEnd Departure => this switch
    {
        CountedLeg counted => counted.Departure,
        SpoiledLeg spoiled => spoiled.Departure,
    };

    /// <summary>The next stop's arrival; null for a leg cut short.</summary>
    public LegEnd? Arrival => this switch
    {
        CountedLeg counted => counted.Arrival,
        SpoiledLeg spoiled => spoiled.Arrival,
    };

    /// <summary>The hydrogen it used, as a fraction of the tank; null with no reading at either end.</summary>
    public double? Hydrogen => this switch
    {
        CountedLeg counted => counted.Hydrogen,
        SpoiledLeg spoiled => spoiled.Hydrogen,
    };

    /// <summary>The quantum fuel it used, the same way.</summary>
    public double? Quantum => this switch
    {
        CountedLeg counted => counted.Quantum,
        SpoiledLeg spoiled => spoiled.Quantum,
    };

    /// <summary>What spoils it; null for a leg that counts.</summary>
    public LegSpoiler? Spoiled => this switch
    {
        CountedLeg => null,
        SpoiledLeg spoiled => spoiled.Reason,
    };

    /// <summary>The fuel of one kind it used, as a fraction of the tank; null with no reading.</summary>
    public double? Used(FuelKind kind) => kind == FuelKind.Hydrogen ? Hydrogen : Quantum;
}

/// <summary>The fuel of one kind a route's legs used, as fractions of the tank.</summary>
/// <param name="Legs">How many legs have a figure of this kind.</param>
/// <param name="Used">Each leg's fuel used, smallest first.</param>
/// <param name="Spread">Their median and quartiles, with at least four legs; with fewer, <paramref name="Used"/> is shown instead.</param>
public sealed record KindFigure(FuelKind Kind, int Legs, IReadOnlyList<double> Used, Spread? Spread);

/// <summary>The figures of one route in one ship (docs/ledger.md "Routes").</summary>
/// <param name="Legs">How many legs that count it has.</param>
/// <param name="Kinds">For each kind of fuel any of its legs has a figure for, hydrogen first.</param>
/// <param name="Versions">The game's versions its legs were flown on, oldest first, when there are more than one; else empty.</param>
public sealed record RouteFigure(string Ship, string From, string To, int Legs, IReadOnlyList<KindFigure> Kinds, IReadOnlyList<string> Versions);

/// <summary>What the fuel report holds (docs/ledger.md "Fuel Between Stops").</summary>
/// <param name="Legs">Every leg, by its departure.</param>
/// <param name="Routes">By ship, then each route with its return beside it.</param>
/// <param name="Unnamed">The legs spoiled only by a stop with no name, listed with their fuel used and in no route's figure.</param>
/// <param name="Spoiled">How many legs each other reason spoiled, in the order of <see cref="LegSpoiler"/>; a reason that spoiled none is left out.</param>
public sealed record LegReport(
    IReadOnlyList<Leg> Legs,
    IReadOnlyList<RouteFigure> Routes,
    IReadOnlyList<SpoiledLeg> Unnamed,
    IReadOnlyList<(LegSpoiler Reason, int Legs)> Spoiled);

/// <summary>The visits to a place (docs/ledger.md "Visits"): how many, and the last one's arrival and ship.</summary>
/// <param name="Ship">The ship's class the last visit was made in; null when not known.</param>
public sealed record VisitFigure(int Visits, DateTimeOffset Last, string? Ship);

/// <summary>The fuel of one kind the next leg usually takes (docs/ledger.md "The Fuel a Leg Usually Takes").</summary>
/// <param name="Used">The fuel used by each leg it is drawn from, smallest first.</param>
/// <param name="Median">The median of <paramref name="Used"/>, from three legs; else null, so that one odd trip is never said to be usual.</param>
/// <param name="Most">The most any of the legs used.</param>
/// <param name="LeftAfterMedian">What the tank would hold after the median; null with no reading now or no median. Below 0 when it would run dry.</param>
/// <param name="LeftAfterMost">What the tank would hold after the most; null with no reading now.</param>
public sealed record UsualFuel(FuelKind Kind, IReadOnlyList<double> Used, double? Median, double Most, double? LeftAfterMedian, double? LeftAfterMost);

/// <summary>
/// Derives the legs between stops from the raw events at each load (DATA-10), and works out the fuel used between
/// stops, in code (<c>CLAUDE.md</c> "Ground Rules"). These are the ledger's queries, which the console report prints and
/// the overlay and the LLM's tools call.
/// </summary>
public static class LedgerLegs
{
    /// <summary>A quantum arrival left by a new target sooner than this is a waypoint, not a stop.</summary>
    public static readonly TimeSpan StopInSpace = TimeSpan.FromMinutes(2);

    /// <summary>A change of a fuel reading smaller than this is noise, and counts as 0.</summary>
    public const double Noise = 0.02;

    /// <summary>With fewer legs than this, each leg's fuel used is shown instead of a spread.</summary>
    private const int LeastForSpread = 4;

    /// <summary>With fewer legs than this, the usual fuel has no median.</summary>
    private const int LeastForUsual = 3;

    /// <summary>
    /// The fuel report for the ledger's records. The routes are told apart by their stops' keys (docs/ledger.md
    /// "Routes"): <paramref name="stopKey"/> maps a raw stop name to the key of the place it stands for, so that two
    /// entity names of one place make one route; without it, the key is the raw name. A route's <c>From</c> and
    /// <c>To</c> are the raw names of its first leg, which name the same place as the rest. <paramref name="startNamesStop"/>
    /// says whether a route's start names a stop no jump named (<see cref="Derive"/>).
    /// </summary>
    public static LegReport Report(IReadOnlyList<LedgerRecord> records, Func<string, string>? stopKey = null, Func<string, string?, bool>? startNamesStop = null)
    {
        var key = stopKey ?? (stop => stop);
        var legs = Derive(records, startNamesStop);
        var routes = Counted(legs)
            .GroupBy(leg => (leg.Ship, From: key(leg.From), To: key(leg.To)))
            .OrderBy(group => group.Key.Ship, StringComparer.Ordinal)
            .ThenBy(group => Min(group.Key.From, group.Key.To), StringComparer.Ordinal)
            .ThenBy(group => Max(group.Key.From, group.Key.To), StringComparer.Ordinal)
            .ThenBy(group => group.Key.From, StringComparer.Ordinal)
            .Select(group => Route(group.Key.Ship, group.First().From, group.First().To, [.. group]))
            .ToList();
        var spoiled = Spoiled(legs)
            .Where(leg => leg.Reason != LegSpoiler.Unnamed)
            .GroupBy(leg => leg.Reason)
            .OrderBy(group => group.Key)
            .Select(group => (group.Key, group.Count()))
            .ToList();
        return new LegReport(legs, routes, [.. Spoiled(legs).Where(leg => leg.Reason == LegSpoiler.Unnamed)], spoiled);
    }

    /// <summary>
    /// Whether a route or a leg between <paramref name="one"/> and <paramref name="other"/> is kept when narrowed to the
    /// raw stop names <paramref name="from"/> and <paramref name="to"/> (docs/voice.md "The Ledger's Queries as Tools"): with both,
    /// one end among each, in either order, so that a route's return stays beside it; with one, an end among it; with
    /// neither, every one. The sets compare the names as they compare them.
    /// </summary>
    public static bool Between(string? one, string? other, IReadOnlySet<string>? from, IReadOnlySet<string>? to)
    {
        bool In(string? stop, IReadOnlySet<string> names) => stop is not null && names.Contains(stop);
        return (from, to) switch
        {
            (null, null) => true,
            ({ } a, null) => In(one, a) || In(other, a),
            (null, { } b) => In(one, b) || In(other, b),
            ({ } a, { } b) => (In(one, a) && In(other, b)) || (In(one, b) && In(other, a)),
        };
    }

    private static IEnumerable<CountedLeg> Counted(IEnumerable<Leg> legs)
    {
        foreach (var leg in legs)
        {
            if (leg is CountedLeg counted)
            {
                yield return counted;
            }
        }
    }

    private static IEnumerable<SpoiledLeg> Spoiled(IEnumerable<Leg> legs)
    {
        foreach (var leg in legs)
        {
            if (leg is SpoiledLeg spoiled)
            {
                yield return spoiled;
            }
        }
    }

    /// <summary>
    /// The fuel the leg from <paramref name="from"/> to <paramref name="to"/> usually takes in <paramref name="ship"/>, for
    /// each kind its legs have a figure for, against the fuel in the tank now. Null when a stop has no name, since then
    /// there is no reading; empty when no leg of that ship and route counts. The route is matched on its stops' keys,
    /// as in <see cref="Report"/>, so that it draws on every leg between the two places, those from a stop a route's start
    /// named included.
    /// </summary>
    public static IReadOnlyList<UsualFuel>? Usual(
        IReadOnlyList<LedgerRecord> records,
        string ship,
        string? from,
        string? to,
        double? hydrogenNow,
        double? quantumNow,
        Func<string, string>? stopKey = null,
        Func<string, string?, bool>? startNamesStop = null)
    {
        if (from is null || to is null)
        {
            return null;
        }

        var key = stopKey ?? (stop => stop);
        var (fromKey, toKey) = (key(from), key(to));
        var legs = Counted(Derive(records, startNamesStop))
            .Where(leg => leg.Ship == ship && key(leg.From) == fromKey && key(leg.To) == toKey)
            .ToList();
        var usual = new List<UsualFuel>();
        foreach (var kind in FuelKinds.All)
        {
            var used = legs.Select(leg => leg.Used(kind)).OfType<double>().Order().ToList();
            if (used.Count == 0)
            {
                continue;
            }

            var now = kind == FuelKind.Hydrogen ? hydrogenNow : quantumNow;
            double? median = used.Count >= LeastForUsual ? LedgerMeasures.Quantile(used, 0.5) : null;
            var most = used[^1];
            usual.Add(new UsualFuel(kind, used, median, most, now - median, now - most));
        }

        return usual;
    }

    /// <summary>
    /// The player's visits to any of the stops named <paramref name="names"/>, compared as the game writes them with case
    /// ignored (docs/ledger.md "Visits"): each a leg's arrival, counted or spoiled, so that a leg cut short, which has
    /// none, is no visit. Null when there is none.
    /// </summary>
    public static VisitFigure? Visits(IReadOnlyList<LedgerRecord> records, IEnumerable<string> names)
    {
        var wanted = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        var arrivals = Derive(records)
            .Where(leg => leg.Arrival is { Name: { } name } && wanted.Contains(name))
            .OrderBy(leg => leg.Arrival!.Time)
            .ToList();
        return arrivals.Count == 0 ? null : new VisitFigure(arrivals.Count, arrivals[^1].Arrival!.Time, arrivals[^1].Ship);
    }

    /// <summary>
    /// The legs of <paramref name="report"/> whose departure falls on <paramref name="day"/> in the PC's local time, in
    /// the order flown, whatever their sessions (docs/ledger.md "A Day's Route"): a filter on the report's own legs, so
    /// that the day's and the report's are one derivation. A leg still in flight is in neither.
    /// </summary>
    public static IReadOnlyList<Leg> Day(LegReport report, DateOnly day, TimeZoneInfo local)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(local);
        return [.. report.Legs
            .Where(leg => LocalCalendar.LocalDate(leg.Departure.Time, local) == day)
            .OrderBy(leg => leg.Departure.Time)];
    }

    /// <summary>
    /// The stop in effect at a time (docs/ledger.md "The Stop at a Time"): on 4.10, the destination of the last
    /// <c>quantum</c> record with <c>arrived</c> at or before it in the same session, as a stop is named, so that a payment
    /// made on foot in a station counts there. The session is the one of the last record at or before the time; before
    /// its first arrival, or before any record, there is none. A raw name, as the ledger keeps it.
    /// </summary>
    public static Func<DateTimeOffset, string?> StopAt(IReadOnlyList<LedgerRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var ordered = records.OrderBy(record => record.Time).ToList();
        var times = ordered.Select(record => record.Time).ToList();
        return time =>
        {
            var at = times.BinarySearch(time);
            at = at >= 0 ? LastAt(times, at) : ~at - 1;
            if (at < 0)
            {
                return null;
            }

            var session = ordered[at].Session;
            for (var index = at; index >= 0; index--)
            {
                var record = ordered[index];
                if (record.Session != session)
                {
                    return null;
                }

                if (record.Kind == LedgerKinds.Quantum && record.State == QuantumStates.Arrived)
                {
                    return record.At?.Destination;
                }
            }

            return null;
        };
    }

    /// <summary>The last index of the time found at <paramref name="index"/>, so that every record at that time counts.</summary>
    private static int LastAt(List<DateTimeOffset> times, int index)
    {
        while (index + 1 < times.Count && times[index + 1] == times[index])
        {
            index++;
        }

        return index;
    }

    /// <summary>
    /// Every leg in the records, by its departure (docs/ledger.md "How a Leg Is Made"). The records are in time order,
    /// as the load gives them.
    /// </summary>
    /// <param name="startNamesStop">
    /// Whether a route's start, with the target set from it, names a stop: a city, a station or an outpost, as the store
    /// of places finds it (docs/ledger.md "A Stop's Name"). Null for no store, and then no start names a stop.
    /// </param>
    internal static List<Leg> Derive(IReadOnlyList<LedgerRecord> records, Func<string, string?, bool>? startNamesStop = null)
    {
        var walk = new Walk(startNamesStop);
        foreach (var record in records)
        {
            walk.Take(record);
        }

        walk.End();
        return [.. walk.Legs.OrderBy(leg => leg.Departure.Time)];
    }


    private static RouteFigure Route(string ship, string from, string to, IReadOnlyList<CountedLeg> legs)
    {
        var kinds = new List<KindFigure>();
        foreach (var kind in FuelKinds.All)
        {
            var used = legs.Select(leg => leg.Used(kind)).OfType<double>().Order().ToList();
            if (used.Count > 0)
            {
                kinds.Add(new KindFigure(
                    kind,
                    used.Count,
                    used,
                    used.Count >= LeastForSpread
                        ? new Spread(LedgerMeasures.Quantile(used, 0.5), LedgerMeasures.Quantile(used, 0.25), LedgerMeasures.Quantile(used, 0.75))
                        : null));
            }
        }

        var versions = legs.Select(leg => leg.Version).OfType<string>().Distinct(StringComparer.Ordinal).Order(VersionOrder.Instance).ToList();
        return new RouteFigure(ship, from, to, legs.Count, kinds, versions.Count > 1 ? versions : []);
    }

    private static string Min(string a, string b) => string.CompareOrdinal(a, b) <= 0 ? a : b;

    private static string Max(string a, string b) => string.CompareOrdinal(a, b) <= 0 ? b : a;

    /// <summary>
    /// The game's version a record came from, without its channel or build: <c>4.10</c> for <c>LIVE 4.10.0.1</c>. Null
    /// for a record that names only a build or a channel (docs/ledger.md "Fuel Between Stops").
    /// </summary>
    internal static string? VersionOf(string? game)
    {
        // The second word: the text after the first run of spaces, up to the next space.
        var text = game.AsSpan().TrimStart(' ');
        var space = text.IndexOf(' ');
        if (space < 0)
        {
            return null;
        }

        var word = text[space..].TrimStart(' ');
        var end = word.IndexOf(' ');
        if (end >= 0)
        {
            word = word[..end];
        }

        if (word.IsEmpty || !char.IsAsciiDigit(word[0]))
        {
            return null;
        }

        var dot = word.IndexOf('.');
        if (dot < 0)
        {
            return null;
        }

        var minor = word[(dot + 1)..];
        var next = minor.IndexOf('.');
        if (next >= 0)
        {
            minor = minor[..next];
        }

        return !word[..dot].ContainsAnyExceptInRange('0', '9') && !minor.IsEmpty && !minor.ContainsAnyExceptInRange('0', '9')
            ? word[..(dot + 1 + minor.Length)].ToString()
            : null;
    }

    /// <summary>A fuel reading from a context, or null when it is none: a 0 with the power off is no reading (#42).</summary>
    private static double? Reading(double? value, bool? power) => value == 0 && power == false ? null : value;

    /// <summary>The fuel used between two readings, with a change under <see cref="Noise"/> as 0.</summary>
    private static double? UsedBetween(double? departure, double? arrival)
    {
        if (departure is not { } left || arrival is not { } reached)
        {
            return null;
        }

        var used = left - reached;
        return Math.Abs(used) < Noise ? 0 : used;
    }

    /// <summary>Orders versions by their numbers, so that <c>4.9</c> comes before <c>4.10</c>.</summary>
    private sealed class VersionOrder : IComparer<string>
    {
        public static readonly VersionOrder Instance = new();

        /// <summary>Compares part by part, with a part that is not a number as 0 and empty parts skipped, allocating nothing.</summary>
        public int Compare(string? x, string? y)
        {
            var left = x.AsSpan();
            var right = y.AsSpan();
            while (true)
            {
                var hasLeft = Next(ref left, out var l);
                var hasRight = Next(ref right, out var r);
                if (!hasLeft || !hasRight)
                {
                    return hasLeft.CompareTo(hasRight);
                }

                if (l != r)
                {
                    return l.CompareTo(r);
                }
            }
        }

        /// <summary>The next part's number, skipping empty parts; false when no part is left.</summary>
        private static bool Next(ref ReadOnlySpan<char> rest, out int number)
        {
            while (!rest.IsEmpty)
            {
                var dot = rest.IndexOf('.');
                var part = dot < 0 ? rest : rest[..dot];
                rest = dot < 0 ? [] : rest[(dot + 1)..];
                if (!part.IsEmpty)
                {
                    number = int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
                    return true;
                }
            }

            number = 0;
            return false;
        }
    }

    /// <summary>
    /// The walk through the records in time order: the leg that is open, the quantum arrival that may turn out to be a
    /// stop in space, the stop the ship is at, and the place the last jump arrived at, which names a stop on 4.10.
    /// </summary>
    private sealed class Walk(Func<string, string?, bool>? startNamesStop)
    {
        private OpenLeg? _open;
        private LedgerRecord? _arrival;
        private Stop _arrivalStop = new(null);
        private Stop _stop = new(null);
        private string? _lastArrived;
        private DateTimeOffset? _session;
        private DateTimeOffset? _lastTime;

        /// <summary>
        /// Each leg, made once the walk is over, since a stop's name can come from a target set after the ship has left
        /// it (docs/ledger.md "A Stop's Name").
        /// </summary>
        private readonly List<Func<Leg>> _legs = [];

        public IEnumerable<Leg> Legs => _legs.Select(leg => leg());

        public void Take(LedgerRecord record)
        {
            if (record.Session != _session && (record.Session is not null || record.Kind == LedgerKinds.SessionStart))
            {
                // A session cut short ended at its last record, so an arrival is held only that long.
                Break(_lastTime ?? record.Time);
                _lastArrived = null;
                _session = record.Session;

                // The stop the session began at, which only a start can name.
                _stop = new Stop(null);
            }

            _lastTime = record.Time;
            switch (record.Kind)
            {
                case LedgerKinds.Landing when record.At?.Landed == true:
                    // A quantum arrival followed by a landing is no stop: the leg goes on to the landing.
                    _arrival = null;
                    _stop = new Stop(_lastArrived);
                    if (_open is not null)
                    {
                        Close(record, _stop);
                    }

                    break;
                case LedgerKinds.Landing when record.At?.Landed == false:
                    Break(record.Time);
                    _open = new OpenLeg(record, _stop);
                    break;
                case LedgerKinds.Quantum when record.State == QuantumStates.Arrived:
                    _lastArrived = record.Destination ?? record.At?.Destination;
                    _arrival = record;
                    _arrivalStop = _stop = new Stop(_lastArrived);
                    break;
                case LedgerKinds.Quantum when record.State == QuantumStates.Targeted:
                    if (_arrival is { } arrival)
                    {
                        _arrival = null;
                        if (record.Time - arrival.Time >= StopInSpace)
                        {
                            // The ship stayed: the arrival was a stop in space, and the target is its departure.
                            if (_open is not null)
                            {
                                Close(arrival, _arrivalStop);
                            }

                            _open = new OpenLeg(record, _arrivalStop);
                        }
                    }

                    // The first target since the stop's arrival names it by the route's start, if no jump did.
                    _stop.Targeted(record.At?.Start, record.Destination, startNamesStop);
                    break;
                case LedgerKinds.Fuel when record.Why == FuelReasons.Refill && _open is not null:
                    _open.Refilled ??= record.Time;
                    break;
                case LedgerKinds.Telemetry when record.State == TelemetryStates.Down && _open is not null:
                    _open.Unwatched ??= record.Time;
                    break;
                case LedgerKinds.SessionEnd or LedgerKinds.GameStop or LedgerKinds.AppStop or LedgerKinds.AppStart or LedgerKinds.ShipCalled:
                    Break(record.Time);
                    break;
            }
        }

        /// <summary>The records ran out: an arrival the ship has stayed at since is a stop; a leg still in flight is in none.</summary>
        public void End()
        {
            if (_open is not null && _arrival is { } arrival && _lastTime - arrival.Time >= StopInSpace)
            {
                Close(arrival, _arrivalStop);
            }
        }

        /// <summary>
        /// The leg can't go on: an arrival the ship stayed at until now is its stop, and else the leg is cut short.
        /// </summary>
        private void Break(DateTimeOffset time)
        {
            if (_open is not null && _arrival is { } arrival && time - arrival.Time >= StopInSpace)
            {
                Close(arrival, _arrivalStop);
            }

            _arrival = null;
            if (_open is { } open)
            {
                _legs.Add(() => new SpoiledLeg(LegSpoiler.CutShort, open.Ship, open.Version, open.Departure, null, null, null));
                _open = null;
            }
        }

        private void Close(LedgerRecord record, Stop stop)
        {
            var open = _open!;
            _open = null;
            _legs.Add(() =>
            {
                var arrival = End(record, stop.Name);
                var hydrogen = UsedBetween(open.Departure.Hydrogen, arrival.Hydrogen);
                var quantum = UsedBetween(open.Departure.Quantum, arrival.Quantum);
                return Finish(open, arrival, record.At, hydrogen, quantum);
            });
        }

        /// <summary>The leg, spoiled by the first reason that holds, in the order of <see cref="LegSpoiler"/>, else counted.</summary>
        private static Leg Finish(OpenLeg open, LegEnd arrival, LedgerContext? at, double? hydrogen, double? quantum)
        {
            SpoiledLeg Spoiled(LegSpoiler reason) => new(reason, open.Ship, open.Version, open.Departure, arrival, hydrogen, quantum);

            if (open.Refilled <= arrival.Time || hydrogen <= -Noise || quantum <= -Noise)
            {
                return Spoiled(LegSpoiler.RefilledOnTheWay);
            }

            if (open.Unwatched <= arrival.Time)
            {
                return Spoiled(LegSpoiler.NotWatched);
            }

            if (open.Ship is not { } ship || at is null || at.Ship != ship)
            {
                return Spoiled(LegSpoiler.ShipChanged);
            }

            if (open.Role != CrewRoles.Pilot || at.Role != CrewRoles.Pilot)
            {
                return Spoiled(LegSpoiler.AsCrew);
            }

            return open.Departure.Name is { } from && arrival.Name is { } to
                ? new CountedLeg(ship, from, to, open.Version, open.Departure, arrival, hydrogen, quantum)
                : Spoiled(LegSpoiler.Unnamed);
        }

        private static LegEnd End(LedgerRecord record, string? name) =>
            new(record.Time, name, Reading(record.At?.Hydrogen, record.At?.Power), Reading(record.At?.Quantum, record.At?.Power));

        /// <summary>
        /// A stop as the walk names it: by the jump that arrived at it, else by the start of the first target set from
        /// its arrival on, when that start names a stop (docs/ledger.md "A Stop's Name").
        /// </summary>
        /// <param name="jumped">The destination of the last jump arrived at in the session; null with none.</param>
        private sealed class Stop(string? jumped)
        {
            private string? _started;
            private bool _targeted;

            public string? Name => jumped ?? _started;

            /// <summary>A target set from this stop: only the first counts, and only its start, when it names a stop.</summary>
            public void Targeted(string? start, string? target, Func<string, string?, bool>? namesStop)
            {
                if (_targeted)
                {
                    return;
                }

                _targeted = true;
                if (jumped is null && start is not null && namesStop is not null && namesStop(start, target))
                {
                    _started = start;
                }
            }
        }

        private sealed class OpenLeg(LedgerRecord departure, Stop stop)
        {
            private LegEnd? _departure;

            /// <summary>Made at its first use, after the walk, once the stop's name is settled.</summary>
            public LegEnd Departure => _departure ??= End(departure, stop.Name);

            public string? Ship { get; } = departure.At?.Ship;

            public string? Role { get; } = departure.At?.Role;

            public string? Version { get; } = VersionOf(departure.Game);

            /// <summary>The first refill since the departure.</summary>
            public DateTimeOffset? Refilled { get; set; }

            /// <summary>The first time the stream went down since the departure.</summary>
            public DateTimeOffset? Unwatched { get; set; }
        }
    }
}
