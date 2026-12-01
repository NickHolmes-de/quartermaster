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
/// <param name="post">Posts to the dispatcher, unless the shutdown has begun.</param>
/// <param name="callout">Hands a case to the callouts' rules, on the dispatcher.</param>
internal sealed class TripFuelCheck(
    Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> records,
    Func<TripNow> now,
    Func<bool> voiceOn,
    Func<string, string> stopKey,
    Action<Action> post,
    Action<CalloutInput> callout,
    TimeProvider time,
    AppLog log)
{
    /// <summary>
    /// For each kind of fuel with a reading now and three legs or more of the route in this ship, what the tank would
    /// hold after the median leg and after the one that used the most (<see cref="LedgerLegs.Usual"/>).
    /// </summary>
    internal static List<TripKind> Kinds(IReadOnlyList<LedgerRecord> records, string ship, string stop, string target, TripNow now, Func<string, string>? stopKey = null) =>
        [.. (LedgerLegs.Usual(records, ship, stop, target, now.Hydrogen, now.Quantum, stopKey) ?? [])
            .Where(u => u.LeftAfterMedian is not null && u.LeftAfterMost is not null)
            .Select(u => new TripKind(u.Kind, u.LeftAfterMedian!.Value, u.LeftAfterMost!.Value))];

    /// <summary>
    /// A quantum target set, on the dispatcher, after the trip has followed it. Nothing is done while voice is off, or
    /// unless the player sits as the pilot at a named stop. Returns the work off the dispatcher, so that a test can wait
    /// for it; a failure is logged by its type.
    /// </summary>
    public Task Targeted()
    {
        var trip = now();
        if (!voiceOn() || !trip.Pilot || trip.Ship is not { } ship || trip.Stop is not { } stop || trip.Target is not { } target)
        {
            return Task.CompletedTask;
        }

        var at = time.GetUtcNow();
        return Task.Run(async () =>
        {
            try
            {
                var kinds = Kinds(await records(CancellationToken.None), ship, stop, target, trip, stopKey);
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
