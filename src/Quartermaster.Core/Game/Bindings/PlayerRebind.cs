namespace Quartermaster.Game.Bindings;

/// <summary>
/// The player's keyboard binding of one action in <c>actionmaps.xml</c>.
/// </summary>
/// <param name="Input">The binding's text as the file writes it: <c>kb1_lalt+n</c>, or <c>kb1_ </c> for a binding the player cleared.</param>
/// <param name="ActivationMode">The activation mode the player chose for it; empty when the file names none.</param>
public sealed record PlayerRebind(string Input, string ActivationMode);
