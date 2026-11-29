namespace Quartermaster.Game.Input;

/// <summary>
/// The keyboard the input queue sends to, so that the tests can stand in for Windows.
/// </summary>
public interface IGameKeyboard
{
    /// <summary>Whether the game's window has the focus, so that a key never goes to another window.</summary>
    bool GameHasFocus();

    /// <summary>
    /// Sends the key downs and ups of <paramref name="steps"/>, in order and at once, so that no other input
    /// comes between them. Gives false when Windows took fewer than all.
    /// </summary>
    bool Send(IReadOnlyList<InputStep> steps);
}
