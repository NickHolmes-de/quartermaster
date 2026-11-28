namespace Quartermaster.GameState;

/// <summary>
/// The least trusted source: the state the actions the input queue sent imply, and the resync of a toggle
/// press. It is called only on the dispatcher.
/// </summary>
internal sealed class AssumedState
{
    private readonly GameStateLayer _layer;
    private readonly ILookup<string, ActionEffect> _effects;
    private readonly TimeProvider _time;

    public AssumedState(GameStateLayer layer, IEnumerable<ActionEffect> effects, TimeProvider time)
    {
        _layer = layer;
        _effects = effects.ToLookup(effect => effect.Action);
        _time = time;

        // A wrong list is found at the start, not at a press.
        foreach (var effect in _effects.SelectMany(group => group))
        {
            var signal = layer.Signal(effect.Signal);
            if (effect.State is { } state ? !signal.RestingStates.Contains(state) : !signal.IsToggle)
            {
                throw new ArgumentException(
                    effect.State is null
                        ? $"{effect.Action} toggles {effect.Signal}, which has not two resting states."
                        : $"{effect.Action} sets {effect.Signal} to {effect.State}, which is not a resting state of it.",
                    nameof(effects));
            }
        }
    }

    /// <summary>
    /// Records what the action the input queue sent at <paramref name="sentAt"/> implies. A toggle of a
    /// signal that is unknown leaves it unknown, since nothing says what it toggled from.
    /// </summary>
    public void ActionSent(string action, DateTimeOffset sentAt)
    {
        foreach (var effect in _effects[action])
        {
            var state = effect.State ?? (_layer.Value(effect.Signal) is { } shown
                ? _layer.Signal(effect.Signal).Opposite(shown.State)
                : null);
            if (state is not null)
            {
                _layer.Publish(effect.Signal, state, SignalSource.Assumed, sentAt);
            }
        }
    }

    /// <summary>
    /// Sets a toggle's signal to the opposite of the state shown (of the state it moves to, for a moving
    /// state), or to its start state from unknown, as assumed state, and sends nothing to the game. A signal a
    /// source claims needs no resync, and one without two resting states has no opposite, so either is left as
    /// it is and the result is false.
    /// </summary>
    public bool Resync(string id)
    {
        var signal = _layer.Signal(id);
        if (_layer.IsClaimed(id) || !signal.IsToggle)
        {
            return false;
        }

        var state = _layer.Value(id) is { } shown ? signal.Opposite(shown.State) : signal.StartState;
        if (state is null)
        {
            return false;
        }

        _layer.Publish(id, state, SignalSource.Assumed, _time.GetUtcNow());
        return true;
    }
}
