namespace Quartermaster.Game.Input;

/// <summary>
/// The game's telemetry service as the input queue sends through it (docs/bindings.md "Sending"). Any thread
/// may call it. The telemetry code implements it, so that this layer knows no source (ADR 0011).
/// </summary>
public interface IActionService
{
    /// <summary>
    /// Raised, off the dispatcher, when the actions it takes may have changed: the list became known, or was
    /// forgotten at the game's stop.
    /// </summary>
    event Action? Changed;

    /// <summary>The action as the service takes it now; null when it does not, so that it goes as scan codes.</summary>
    TriggerableAction? Find(string name);

    /// <summary>Runs the action, with a hold for an action that can be held, and gives the game's answer.</summary>
    /// <exception cref="Exception">The call failed: the service is gone, did not answer in time, or broke off.</exception>
    Task<TriggerAnswer> TriggerAsync(string name, TimeSpan? hold, CancellationToken cancellationToken);
}

/// <summary>An action the service takes, as <c>ListTriggerableActions</c> lists it.</summary>
/// <param name="Name">The action's name, as in <c>actionmaps.xml</c>.</param>
/// <param name="Holdable">Whether it takes <c>hold_ms</c>.</param>
public sealed record TriggerableAction(string Name, string Category, bool Holdable);

/// <summary>The game's answer to <c>TriggerGameAction</c>.</summary>
/// <param name="Name">The status's name, such as <c>MAP_INACTIVE</c>, for the log.</param>
public sealed record TriggerAnswer(TriggerStatus Status, string Name)
{
    /// <summary>Whether the game took the action: <c>OK</c>, or <c>FILTERED</c>, taken but blocked now.</summary>
    public bool Taken => Status is TriggerStatus.Ok or TriggerStatus.Filtered;
}

/// <summary>The statuses of <c>TriggerGameActionStatus</c> the app tells apart.</summary>
public enum TriggerStatus
{
    /// <summary>Any other: unspecified, or one not yet seen, such as <c>RATE_LIMITED</c>.</summary>
    Other,

    Ok,

    Filtered,

    MapInactive,

    Failed,
}
