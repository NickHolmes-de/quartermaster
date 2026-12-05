namespace Quartermaster.Game;

/// <summary>
/// A running game's process, as far as the app may read it.
/// </summary>
/// <param name="ExecutablePath">The path of its executable, or null when Windows refused the handle.</param>
/// <param name="StartTime">When its process started, or null when Windows refused the handle.</param>
public sealed record RunningGame(string? ExecutablePath, DateTimeOffset? StartTime);
