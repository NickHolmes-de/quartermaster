using Mags.Game;

namespace Mags.App;

/// <summary>
/// The game's folder for one channel, found one way for the background app and every command (docs/game.md "The
/// Folder and the Channel"): the folder given, then the running game's, then the setting's (for when Windows refuses
/// the process's path), then LIVE in the default install folder.
/// </summary>
internal static class GameFolders
{
    /// <summary>LIVE in the default install folder.</summary>
    public static string Default { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Roberts Space Industries", "StarCitizen", GameInstall.Live);

    /// <summary>
    /// The folder, in the order: <paramref name="given"/>, then <paramref name="running"/>, then
    /// <paramref name="setting"/>, then <paramref name="defaultFolder"/>. Null when the folder given names no channel's
    /// folder, or when none of the others gives one. The running game and the setting are asked only when needed.
    /// </summary>
    /// <param name="setting">The setting's folder, once <see cref="GameFolderCheck"/> passed it (GAME-21); null when none is set or it failed.</param>
    public static GameInstall? Find(string? given, Func<GameInstall?> running, Func<GameInstall?> setting, string? defaultFolder)
    {
        ArgumentNullException.ThrowIfNull(running);
        ArgumentNullException.ThrowIfNull(setting);
        if (!string.IsNullOrWhiteSpace(given))
        {
            return GameInstall.FromSetting(given);
        }

        return running() ?? setting() ?? GameInstall.FromSetting(defaultFolder);
    }

    /// <summary>
    /// The running game's folder, while it runs: its process's, or the setting's when Windows refused the process's
    /// path. Null while the game is absent, and never the default, which is a guess that could read another channel's
    /// files.
    /// </summary>
    /// <param name="setting">The setting's folder, once <see cref="GameFolderCheck"/> passed it (GAME-21); null when none is set or it failed.</param>
    public static GameInstall? WhileRunning(bool isRunning, GameInstall? running, Func<GameInstall?> setting) =>
        isRunning ? Find(null, () => running, setting, defaultFolder: null) : null;

    /// <summary>The folder of the game's process, from its path; null when it is absent or its path was refused.</summary>
    public static GameInstall? Of(RunningGame? game) =>
        game?.ExecutablePath is { } path ? GameInstall.FromExecutable(path) : null;
}
