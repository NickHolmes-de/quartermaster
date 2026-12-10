namespace Mags.Game.Input;

/// <summary>
/// The game's telemetry service as the input queue sends through it (docs/bindings.md "Sending"). Any thread
/// may call it. The telemetry code implements it, so that this layer knows no source
/// (docs/app-wiring.md "The Projects").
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
