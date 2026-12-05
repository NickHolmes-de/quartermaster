using Quartermaster.Game.Telemetry.Decoding;
using Quartermaster.GameState;
using Quartermaster.Logging;

namespace Quartermaster.Game.Telemetry.Layer;

/// <summary>
/// The most trusted source of the game-state layer: the signals the telemetry stream reports, each claimed
/// while the stream reports it (docs/game.md "The Game-State Layer", docs/telemetry-signals.md "What the App
/// Takes From It"). It is called only on the dispatcher, with the frames <see cref="TelemetryFeed"/> found
/// changed.
/// </summary>
public sealed class TelemetrySignalSource
{
    private readonly GameStateLayer _layer;
    private readonly HashSet<string> _withActions;
    private readonly AppLog _log;

    /// <summary>Each signal claimed, with the state last published.</summary>
    private readonly Dictionary<string, string> _claimed = new(StringComparer.Ordinal);

    /// <summary>The readings telemetry has set, so that the stream's end turns each unknown.</summary>
    private readonly HashSet<string> _readingsSet = new(StringComparer.Ordinal);

    /// <summary>The signals whose unnamed value has been logged, so that each is logged once.</summary>
    private readonly HashSet<string> _unnamedLogged = new(StringComparer.Ordinal);

    /// <param name="effects">The actions and the signals they change, so that a released signal with actions
    /// passes its last state to assumed state.</param>
    public TelemetrySignalSource(GameStateLayer layer, IEnumerable<ActionEffect> effects, AppLog log)
    {
        _layer = layer;
        _withActions = effects.Select(effect => effect.Signal).ToHashSet(StringComparer.Ordinal);
        _log = log;
    }

    /// <summary>The signals telemetry claims now.</summary>
    public IReadOnlyCollection<string> Claimed => _claimed.Keys;

    /// <summary>
    /// Takes a frame's states, received at <paramref name="time"/>. A signal with a named state is claimed and
    /// published when it changed; one with a value the table does not name is released; a claimed signal the
    /// frame does not report, since its part went, is released and handed to assumed state.
    /// </summary>
    internal void Apply(IReadOnlyDictionary<string, TelemetryState> states, DateTimeOffset time)
    {
        foreach (var (id, value) in states)
        {
            if (value.State is not { } state)
            {
                if (_unnamedLogged.Add(id))
                {
                    _log.Info($"The telemetry stream gives {id} the value {value.Value}, which the app does not name, so the other sources show it");
                }

                if (_claimed.Remove(id))
                {
                    _layer.Release(id, SignalSource.Telemetry);
                }

                continue;
            }

            if (_claimed.TryGetValue(id, out var last) && last == state)
            {
                continue;
            }

            // Published before it is claimed, so that a subscriber is never told unknown in between.
            _layer.Publish(id, state, SignalSource.Telemetry, time);
            if (_claimed.TryAdd(id, state))
            {
                _layer.Claim(id, SignalSource.Telemetry);
            }
            else
            {
                _claimed[id] = state;
            }
        }

        foreach (var id in _claimed.Keys.Where(id => !states.ContainsKey(id)).ToArray())
        {
            HandOver(id, time);
        }
    }

    /// <summary>
    /// Takes the readings the gate let through, received at <paramref name="time"/>: each is set to its number,
    /// or to unknown when it is null (docs/game.md "The Game-State Layer"). A change names its reading by its index
    /// in <paramref name="names"/>, the build's readings, which are joined to the values here, on the dispatcher.
    /// </summary>
    internal void ApplyReadings(IReadOnlyList<string> names, ReadOnlySpan<ReadingChange> changes, DateTimeOffset time)
    {
        foreach (var (index, value) in changes)
        {
            var id = names[index];
            _layer.PublishReading(id, value, time);
            _readingsSet.Add(id);
        }
    }

    /// <summary>
    /// The stream stopped at <paramref name="time"/>: every signal is released, as on leaving the seat, and
    /// every reading turns unknown.
    /// </summary>
    public void Ended(DateTimeOffset time)
    {
        foreach (var id in _readingsSet)
        {
            _layer.PublishReading(id, null, time);
        }

        _readingsSet.Clear();
        foreach (var id in _claimed.Keys.ToArray())
        {
            HandOver(id, time);
        }
    }

    /// <summary>
    /// Releases a claimed signal. One with actions passes its last state to assumed state, a moving state the
    /// state it moves to, so that it is shown as assumed; the others show what the other sources hold, which is
    /// unknown unless <c>Game.log</c> set them. While the game is not running, the signal turns unknown, as at the
    /// game's stop.
    /// </summary>
    private void HandOver(string id, DateTimeOffset time)
    {
        var last = _claimed[id];
        _claimed.Remove(id);
        if (!GameSignals.IsRunning(_layer.Value(GameSignals.GameStatus)?.State))
        {
            _layer.Release(id, SignalSource.Telemetry);
            _layer.ResetToUnknown([id], time);
            return;
        }

        if (_withActions.Contains(id))
        {
            _layer.Publish(id, _layer.Signal(id).Resting(last), SignalSource.Assumed, time);
        }

        _layer.Release(id, SignalSource.Telemetry);
    }
}
