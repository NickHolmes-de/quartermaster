namespace Quartermaster.Game.Input;

/// <summary>An action the service takes, as <c>ListTriggerableActions</c> lists it.</summary>
/// <param name="Name">The action's name, as in <c>actionmaps.xml</c>.</param>
/// <param name="Holdable">Whether it takes <c>hold_ms</c>.</param>
public sealed record TriggerableAction(string Name, string Category, bool Holdable);
