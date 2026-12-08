namespace Mags.Game;

/// <summary>
/// A running game's process, as far as the app may read it.
/// </summary>
/// <param name="ExecutablePath">The path of its executable, or null when Windows refused the handle.</param>
/// <param name="StartTime">When its process started, or null when Windows refused the handle.</param>
/// <param name="ProcessId">
/// Its process's ID, from the list of processes, which the overlay compares with the foreground window's
/// (docs/overlay.md "Being in Front"); null where it is not known, as in a test.
/// </param>
public sealed record RunningGame(string? ExecutablePath, DateTimeOffset? StartTime, int? ProcessId = null);
