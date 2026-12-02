using Quartermaster.Ledger;
using Quartermaster.Logging;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.App;

/// <summary>
/// Fuel for the trip (docs/voice.md "Fuel for the Trip"): at a quantum target set, works out the fuel the trip usually
/// takes in this ship, off the dispatcher, from the ledger's records and what the game shows now
/// (<see cref="CurrentTrip"/>), and hands it to the callouts' rules on the dispatcher as a <see cref="TripFuel"/>.
/// </summary>
/// <param name="records">Reads the ledger's records: <see cref="LedgerQueries.FromFile"/>.</param>
/// <param name="now">What the game shows now: <see cref="CurrentTrip.Now"/>, read on the dispatcher.</param>
/// <param name="voiceOn">Whether voice is on, so that nothing is worked out while it is off.</param>
/// <param name="stopKey">The key a stop's legs are grouped by: <see cref="StopNames.KeysThrough"/>.</param>
/// <param name="startNamesStop">Whether a route's start names a stop no jump named: <see cref="StopNames.StartsThrough"/>.</param>
/// <param name="post">Posts to the dispatcher, unless the shutdown has begun.</param>
/// <param name="callout">Hands a case to the callouts' rules, on the dispatcher.</param>
internal sealed class TripFuelCheck(
    Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> records,
    Func<TripNow> now,
    Func<bool> voiceOn,
    Func<string, string> stopKey,
    Func<string, string?, bool> startNamesStop,
    Action<Action> post,
    Action<CalloutInput> callout,
    TimeProvider time,
    AppLog log)
{
    /// <summary>The time of a target set with no stop known, waiting for the route line after it; null with none.</summary>
    private DateTimeOffset? _awaitingStart;

    /// <summary>The time of the last route line, which a target set just after it is paired with.</summary>
    private DateTimeOffset? _lastRoute;

    /// <summary>
    /// For each kind of fuel with a reading now and three legs or more of the route in this ship, what the tank would
    /// hold after the median leg and after the one that used the most (<see cref="LedgerLegs.Usual"/>).
    /// </summary>
    internal static List<TripKind> Kinds(
        IReadOnlyList<LedgerRecord> records,
        string ship,
        string stop,
        string target,
        TripNow now,
        Func<string, string>? stopKey = null,
        Func<string, string?, bool>? startNamesStop = null) =>
        [.. (LedgerLegs.Usual(records, ship, stop, target, now.Hydrogen, now.Quantum, stopKey, startNamesStop) ?? [])
            .Where(u => u.LeftAfterMedian is not null && u.LeftAfterMost is not null)
            .Select(u => new TripKind(u.Kind, u.LeftAfterMedian!.Value, u.LeftAfterMost!.Value))];

    /// <summary>
    /// A quantum target set at <paramref name="at"/>, the line's time, on the dispatcher, after the trip has followed it.
    /// With a stop a jump named, the fuel is worked out now. With none, the start of the route line beside the target
    /// line names the stop instead (docs/ledger.md "A Stop's Name"), paired as the recorder pairs them
    /// (<see cref="Recorder.Beside"/>): now, when that line came just before, and else at the one just after
    /// (<see cref="Routed"/>). Returns the work off the dispatcher, so that a test can wait for it.
    /// </summary>
    public Task Targeted(DateTimeOffset at)
    {
        _awaitingStart = null;
        if (now().Stop is { } stop)
        {
            return Check(stop);
        }

        if (_lastRoute is { } route && Recorder.Beside(route, at))
        {
            return Check(now().Start);
        }

        _awaitingStart = at;
        return Task.CompletedTask;
    }

    /// <summary>
    /// A route line at <paramref name="at"/>, on the dispatcher, after the trip has followed it: when a target set with
    /// no stop waits for it, and it is beside the target line, the fuel is worked out from the route's start. A route
    /// line at a fuel request, with no target set beside it, does nothing.
    /// </summary>
    public Task Routed(DateTimeOffset at)
    {
        _lastRoute = at;
        if (_awaitingStart is not { } target)
        {
            return Task.CompletedTask;
        }

        _awaitingStart = null;
        return Recorder.Beside(target, at) ? Check(now().Start) : Task.CompletedTask;
    }

    /// <summary>
    /// Works out the fuel from <paramref name="from"/> to the target. Nothing is done while voice is off, or unless the
    /// player sits as the pilot at a named stop. A failure is logged by its type.
    /// </summary>
    private Task Check(string? from)
    {
        var trip = now();
        if (!voiceOn() || !trip.Pilot || trip.Ship is not { } ship || from is not { } stop || trip.Target is not { } target)
        {
            return Task.CompletedTask;
        }

        var at = time.GetUtcNow();
        return Task.Run(async () =>
        {
            try
            {
                var kinds = Kinds(await records(CancellationToken.None), ship, stop, target, trip, stopKey, startNamesStop);
                if (kinds.Count > 0)
                {
                    post(() => callout(new TripFuel(at, target, kinds)));
                }
            }
            catch (Exception e)
            {
                log.Error("The fuel for the trip could not be worked out", e);
            }
        });
    }
}
