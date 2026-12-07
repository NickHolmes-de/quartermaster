namespace Quartermaster.Game.Bindings;

/// <summary>
/// An action, known by its action map and name together, since a name may be in more than one map.
/// </summary>
public readonly record struct ActionId(string ActionMap, string Name);
