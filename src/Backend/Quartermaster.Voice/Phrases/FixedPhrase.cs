namespace Quartermaster.Voice.Phrases;

/// <summary>
/// A fixed phrase: a command spoken to the game, recognised on the PC, and the one action of the bindings table it
/// maps to (docs/voice-commands.md "The First List", GAME-15).
/// </summary>
/// <param name="Phrase">The phrase, as the table writes it once normalised: <c>deploy landing gear</c>.</param>
/// <param name="Variants">The other ways of saying it that match, normalised too.</param>
/// <param name="ActionMap">The action's map, as <c>actionmaps.xml</c> names it: <c>spaceship_movement</c>.</param>
/// <param name="Action">The action, as <c>actionmaps.xml</c> names it: <c>v_deploy_landing_system</c>.</param>
/// <param name="Destructive">
/// Whether the action can't be undone and costs the player their ship, their seat or their life, so that it waits for
/// a confirmation (docs/voice-commands.md "Destructive Actions").
/// </param>
public sealed record FixedPhrase(string Phrase, IReadOnlyList<string> Variants, string ActionMap, string Action, bool Destructive = false)
{
    /// <summary>The name the log and the LLM's tool know it by: <c>deploy_landing_gear</c>, made once.</summary>
    public string Name { get; } = Phrase.Replace(' ', '_');
}
