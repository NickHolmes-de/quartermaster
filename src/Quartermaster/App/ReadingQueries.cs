using Quartermaster.Game.Telemetry.Decoding;
using Quartermaster.GameState;
using Quartermaster.Voice.Llm;

namespace Quartermaster.App;

/// <summary>What the dispatcher knows of the hydrogen now: the ship, the seat, the tank and the minutes left at this burn.</summary>
/// <param name="Ship">The ship's class while the player sits in it; null with none.</param>
/// <param name="MinutesLeft">The minutes of hydrogen left at the current burn; null with no reading.</param>
internal sealed record HydrogenNow(string? Ship, bool Pilot, bool Landed, double? InTank, double? MinutesLeft);

/// <summary>
/// The player's character as the game-state layer holds it now, unrounded, each value null when the layer holds none
/// or, for a signal, when telemetry did not show it.
/// </summary>
/// <param name="Hunger">The game's <c>hunger</c>, a fraction that falls as the character goes hungry.</param>
/// <param name="Thirst">The game's <c>thirst</c>, a fraction that falls as the character goes thirsty.</param>
/// <param name="Breathable"><c>yes</c> or <c>no</c>, as telemetry shows it.</param>
internal sealed record PlayerNow(
    double? Health,
    double? Oxygen,
    double? Hunger,
    double? Thirst,
    double? BodyTemperature,
    double? HeartRate,
    string? Breathable,
    double? OutsideTemperature,
    double? CrimeStat)
{
    /// <summary>
    /// The player's state from <paramref name="layer"/>, read on the dispatcher; null with no stream: no frame yet, or
    /// none for <see cref="TelemetryFeed.StalledAfter"/>, since the layer holds a value unchanged through a stall.
    /// </summary>
    /// <param name="lastFrame">The time of the feed's last frame, <see cref="TelemetryFeed.LastFrame"/>.</param>
    public static PlayerNow? From(GameStateLayer layer, DateTimeOffset? lastFrame, DateTimeOffset now)
    {
        if (lastFrame is not { } last || now - last > TelemetryFeed.StalledAfter)
        {
            return null;
        }

        double? Read(string id) => layer.Read(id)?.Number;

        // A signal counts only when telemetry shows it, so that a guess is never said as the state.
        var breathable = layer.Value(GameSignals.Breathable) is { Source: SignalSource.Telemetry } shown ? shown.State : null;
        return new PlayerNow(
            Read(GameReadings.Health),
            Read(GameReadings.Oxygen),
            Read(GameReadings.Hunger),
            Read(GameReadings.Thirst),
            Read(GameReadings.BodyTemperature),
            Read(GameReadings.HeartRate),
            breathable,
            Read(GameReadings.ExternalTemperature),
            Read(GameReadings.CrimeStat));
    }
}

/// <summary>
/// The game's readings as the LLM's tools (docs/voice.md "The Game's Readings as Tools"). The hydrogen at this burn is
/// the callouts' own <c>HydrogenEndurance</c>, and the player's state the game-state layer's, both on the dispatcher, so
/// each query is posted there and its answer awaited, so that it is read at the moment asked and the tool and the
/// callouts never disagree.
/// </summary>
/// <param name="post">Posts an item to the dispatcher.</param>
/// <param name="read">Reads the hydrogen now; called on the dispatcher.</param>
/// <param name="player">Reads the player's state now, null with no stream; called on the dispatcher.</param>
internal sealed class ReadingQueries(Action<Action> post, Func<HydrogenNow> read, Func<PlayerNow?> player) : IGameReadings
{
    public const string NoShipNote = "no ship seated";
    public const string NotPilotNote = "not flying as pilot";
    public const string LandedNote = "landed";
    public const string NoReadingNote = "no reading at this burn";

    public Task<EnduranceResult> HydrogenAsync(CancellationToken cancellation) =>
        OnDispatcherAsync(() => Result(read()), cancellation);

    public Task<PlayerStatusResult> PlayerStatusAsync(CancellationToken cancellation) =>
        OnDispatcherAsync(() => Result(player()), cancellation);

    /// <summary>The result for <paramref name="now"/>: the time it lasts, or the note that says why there is none.</summary>
    internal static EnduranceResult Result(HydrogenNow now)
    {
        if (now.Ship is not { } ship)
        {
            return new EnduranceResult(null, null, null, NoShipNote);
        }

        var name = GameName.OfShip(ship);
        var inTank = now.InTank is { } fraction ? Figures.Share(fraction) : null;
        var note = !now.Pilot ? NotPilotNote
            : now.Landed ? LandedNote
            : now.MinutesLeft is null ? NoReadingNote
            : null;
        return new EnduranceResult(name, inTank, note is null ? Figures.Duration(now.MinutesLeft!.Value) : null, note);
    }

    /// <summary>
    /// The result for <paramref name="now"/>: each field rounded by <see cref="Figures"/> and banded by
    /// <see cref="StatusBands"/>, <c>unknown</c> where the layer holds no value; or the note "no stream".
    /// </summary>
    internal static PlayerStatusResult Result(PlayerNow? now) => now is null
        ? new PlayerStatusResult(Note: StatusBands.NoStreamNote)
        : new PlayerStatusResult(
            Health: StatusField.Of(now.Health, Figures.Share, StatusBands.Health),
            Oxygen: StatusField.Of(now.Oxygen, Figures.Share, StatusBands.Oxygen),
            Food: StatusField.Of(now.Hunger, Figures.Share, StatusBands.Food),
            Drink: StatusField.Of(now.Thirst, Figures.Share, StatusBands.Drink),
            BodyTemperature: StatusField.Of(now.BodyTemperature, c => Figures.Degrees(c, 1), StatusBands.BodyTemperature),
            HeartRate: StatusField.Of(now.HeartRate, Figures.BeatsPerMinute, StatusBands.HeartRate),
            Breathable: StatusField.State(now.Breathable),
            OutsideTemperature: StatusField.Of(now.OutsideTemperature, c => Figures.Degrees(c, 0)),
            CrimeStat: StatusField.Of(now.CrimeStat, level => Figures.Count((long)Math.Round(level, MidpointRounding.AwayFromZero))));

    /// <summary>Runs <paramref name="work"/> on the dispatcher and awaits its answer, or the end of the exchange.</summary>
    private async Task<T> OnDispatcherAsync<T>(Func<T> work, CancellationToken cancellation)
    {
        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        post(() =>
        {
            try
            {
                answer.TrySetResult(work());
            }
            catch (Exception e)
            {
                answer.TrySetException(e);
            }
        });
        return await answer.Task.WaitAsync(cancellation).ConfigureAwait(false);
    }
}
