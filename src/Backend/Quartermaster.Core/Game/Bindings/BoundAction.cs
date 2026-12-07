namespace Quartermaster.Game.Bindings;

/// <summary>
/// One action of the table, with the keyboard binding the player uses for it.
/// </summary>
/// <param name="Action">The action, from the table of defaults.</param>
/// <param name="Binding">The key and modifiers the player uses; null when the action has no keyboard binding.</param>
/// <param name="ActivationMode">How the game expects it pressed: the player's choice, else the default; empty when neither names one.</param>
/// <param name="IsRebound">Whether the player's file binds it on the keyboard, a cleared binding included.</param>
public sealed record BoundAction(DefaultAction Action, KeyBinding? Binding, string ActivationMode, bool IsRebound);
