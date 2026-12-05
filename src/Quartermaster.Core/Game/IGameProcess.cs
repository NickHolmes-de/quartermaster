namespace Quartermaster.Game;

/// <summary>
/// Looks for the game's process.
/// </summary>
public interface IGameProcess
{
    /// <summary>
    /// The running game, or null when no <c>StarCitizen.exe</c> runs.
    /// </summary>
    RunningGame? Find();
}
