namespace Quartermaster.Game.Bindings;

/// <summary>
/// One action of the game's default profile, as the generated table <see cref="DefaultActions"/> holds it
/// (ADR 0006, docs/bindings.md "The Table").
/// </summary>
/// <param name="ActionMap">The action map it is in, as <c>actionmaps.xml</c> names it: <c>spaceship_movement</c>.</param>
/// <param name="Name">The action, as <c>actionmaps.xml</c> names it: <c>v_toggle_landing_system</c>.</param>
/// <param name="Binding">Its default keyboard binding as <c>actionmaps.xml</c> writes one: <c>kb1_lalt+n</c>; empty when it has none.</param>
/// <param name="ActivationMode">How the game expects it pressed by default (<c>tap</c>, <c>hold</c>, <c>double_tap</c>); empty when the profile names none.</param>
/// <param name="Category">The heading the game's key-bindings screen shows it under: <c>Flight - Movement</c>.</param>
/// <param name="DisplayName">The name the game shows for it: <c>Landing System (Toggle)</c>; empty when the game shows none.</param>
public sealed record DefaultAction(string ActionMap, string Name, string Binding, string ActivationMode, string Category, string DisplayName);
