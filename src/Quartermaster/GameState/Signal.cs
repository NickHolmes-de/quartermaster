namespace Quartermaster.GameState;

/// <summary>
/// A named piece of the game's state the app reads, such as <c>landing_gear</c>: the states it can take,
/// its state at the game's start, the state counted as on, and the
/// moving states it passes through on the way to a resting state.
/// </summary>
internal sealed class Signal
{
    private readonly IReadOnlyDictionary<string, string> _movesTo;

    /// <param name="states">The resting states.</param>
    /// <param name="startState">The state assumed at the game's start; null when the signal has none, so that it
    /// stays unknown until a source sets it.</param>
    /// <param name="onState">The state counted as on, the others as off; null when none is on.</param>
    /// <param name="moving">Each moving state, with the resting state it moves to.</param>
    public Signal(
        string id,
        string[] states,
        string? startState,
        string? onState = null,
        IReadOnlyDictionary<string, string>? moving = null)
    {
        moving ??= new Dictionary<string, string>();
        if (states.Length == 0)
        {
            throw new ArgumentException($"{id} has no states.", nameof(states));
        }

        if (startState is not null && !states.Contains(startState))
        {
            throw new ArgumentException($"The start state of {id} is not one of its resting states.", nameof(startState));
        }

        if (onState is not null && !states.Contains(onState))
        {
            throw new ArgumentException($"The on state of {id} is not one of its resting states.", nameof(onState));
        }

        foreach (var (state, to) in moving)
        {
            if (states.Contains(state) || !states.Contains(to))
            {
                throw new ArgumentException($"The moving state {state} of {id} does not move to a resting state.", nameof(moving));
            }
        }

        Id = id;
        RestingStates = states;
        States = [.. states, .. moving.Keys];
        StartState = startState;
        OnState = onState;
        _movesTo = moving;
    }

    public string Id { get; }

    /// <summary>
    /// Every state, the resting states first, then the moving ones.
    /// </summary>
    public IReadOnlyList<string> States { get; }

    /// <summary>
    /// The states the signal rests in; assumed state sets only these.
    /// </summary>
    public IReadOnlyList<string> RestingStates { get; }

    /// <summary>
    /// The state assumed at the game's start; null when the signal has none.
    /// </summary>
    public string? StartState { get; }

    /// <summary>
    /// The state counted as on, such as <c>down</c> for the
    /// landing gear; null when none is on.
    /// </summary>
    public string? OnState { get; }

    /// <summary>
    /// Whether a toggle can flip it: it has two resting states.
    /// </summary>
    public bool IsToggle => RestingStates.Count == 2;

    /// <summary>
    /// The resting state <paramref name="state"/> moves to, or the state itself when it is resting.
    /// </summary>
    public string Resting(string state) => _movesTo.TryGetValue(state, out var to) ? to : state;

    /// <summary>
    /// Whether <paramref name="state"/> counts as on: it is the on state, or moves to it.
    /// </summary>
    public bool IsOn(string state) => OnState is not null && Resting(state) == OnState;

    /// <summary>
    /// The state a toggle turns <paramref name="state"/> into, for a signal of two resting states: the other
    /// resting state, or for a moving state the one it does not move to.
    /// </summary>
    public string Opposite(string state)
    {
        if (!IsToggle)
        {
            throw new InvalidOperationException($"{Id} has {RestingStates.Count} resting states, so it has no opposite.");
        }

        return Resting(state) == RestingStates[0] ? RestingStates[1] : RestingStates[0];
    }
}
