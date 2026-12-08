namespace Mags.Protocol;

/// <summary>
/// A fixed phrase whose action has no keyboard binding, which the Phrases page lists (docs/voice-commands.md "The First
/// List"), as <c>voice check</c> gives it: the <paramref name="Phrase"/> and its <paramref name="Variants"/>, where the
/// game's key-bindings screen shows its action, and the action's map and name.
/// </summary>
/// <param name="Phrase">The phrase, such as "deploy landing gear".</param>
/// <param name="Variants">The other ways of saying it that match.</param>
/// <param name="Category">
/// The category the game's key-bindings screen shows the action under, cleaned (GAME-13); null when the action is not in
/// the game's actions table.
/// </param>
/// <param name="ActionName">The action's name on that screen, cleaned, with a written line break as a space; null as <paramref name="Category"/> is.</param>
/// <param name="ActionMap">The action's map, such as <c>spaceship_movement</c>.</param>
/// <param name="Action">The action's name in its map, such as <c>v_deploy_landing_system</c>.</param>
public sealed record UnboundPhrase(string Phrase, IReadOnlyList<string> Variants, string? Category, string? ActionName, string ActionMap, string Action);
