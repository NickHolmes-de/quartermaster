using Quartermaster.Voice.Llm;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.App;

/// <summary>What the dispatcher knows of the hydrogen now: the ship, the seat, the tank and the minutes left at this burn.</summary>
/// <param name="Ship">The ship's class while the player sits in it; null with none.</param>
/// <param name="MinutesLeft">The minutes of hydrogen left at the current burn; null with no reading.</param>
internal sealed record HydrogenNow(string? Ship, bool Pilot, bool Landed, double? InTank, double? MinutesLeft);

/// <summary>
/// The game's readings as the LLM's tools (docs/voice.md "The Game's Readings as Tools"). The hydrogen at this burn is
/// the callouts' own <c>HydrogenEndurance</c>, which is fed on the dispatcher, so the query is posted there and its
/// answer awaited, so that it is read at the moment asked and the tool and the callouts never disagree.
/// </summary>
/// <param name="post">Posts an item to the dispatcher.</param>
/// <param name="read">Reads the hydrogen now; called on the dispatcher.</param>
internal sealed class ReadingQueries(Action<Action> post, Func<HydrogenNow> read) : IGameReadings
{
    public const string NoShipNote = "no ship seated";
    public const string NotPilotNote = "not flying as pilot";
    public const string LandedNote = "landed";
    public const string NoReadingNote = "no reading at this burn";

    public async Task<EnduranceResult> HydrogenAsync(CancellationToken cancellation)
    {
        var answer = new TaskCompletionSource<EnduranceResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        post(() =>
        {
            try
            {
                answer.TrySetResult(Result(read()));
            }
            catch (Exception e)
            {
                answer.TrySetException(e);
            }
        });
        return await answer.Task.WaitAsync(cancellation).ConfigureAwait(false);
    }

    /// <summary>The result for <paramref name="now"/>: the time it lasts, or the note that says why there is none.</summary>
    internal static EnduranceResult Result(HydrogenNow now)
    {
        if (now.Ship is not { } ship)
        {
            return new EnduranceResult(null, null, null, NoShipNote);
        }

        var name = SpokenText.ShipName(ship);
        var inTank = now.InTank is { } fraction ? Figures.Share(fraction) : null;
        var note = !now.Pilot ? NotPilotNote
            : now.Landed ? LandedNote
            : now.MinutesLeft is null ? NoReadingNote
            : null;
        return new EnduranceResult(name, inTank, note is null ? Figures.Duration(now.MinutesLeft!.Value) : null, note);
    }
}
