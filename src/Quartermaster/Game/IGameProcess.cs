namespace Quartermaster.Game;

/// <summary>
/// Looks for the game's process.
/// </summary>
internal interface IGameProcess
{
    /// <summary>
    /// The running game, or null when no <c>StarCitizen.exe</c> runs.
    /// </summary>
    RunningGame? Find();
}

/// <summary>
/// A running game's process, as far as the app may read it.
/// </summary>
/// <param name="ExecutablePath">The path of its executable, or null when Windows refused the handle.</param>
/// <param name="StartTime">When its process started, or null when Windows refused the handle.</param>
internal sealed record RunningGame(string? ExecutablePath, DateTimeOffset? StartTime);
