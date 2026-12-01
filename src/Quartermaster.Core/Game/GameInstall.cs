namespace Quartermaster.Game;

/// <summary>
/// The game's folder for one channel, <c>&lt;install&gt;\StarCitizen\&lt;channel&gt;</c>, which holds
/// <c>Game.log</c>, <c>Data.p4k</c> and the player's <c>user</c> folder, and the channel it is for
/// (docs/game.md "The Folder and the Channel").
/// </summary>
/// <param name="Folder">The channel's folder, such as <c>C:\Program Files\Roberts Space Industries\StarCitizen\LIVE</c>.</param>
/// <param name="Channel">The channel, the folder's name in capitals: <c>LIVE</c>, <c>PTU</c>, <c>TECH-PREVIEW</c>.</param>
public sealed record GameInstall(string Folder, string Channel)
{
    /// <summary>
    /// The game's executable, as Windows names its process.
    /// </summary>
    public const string ExecutableName = "StarCitizen.exe";

    /// <summary>The channel of the live game, and of the default install folder.</summary>
    public const string Live = "LIVE";

    private const string BinFolder = "Bin64";

    /// <summary>
    /// The install the running game is in, from its path, <c>&lt;folder&gt;\Bin64\StarCitizen.exe</c>; null
    /// when the path is not of that shape.
    /// </summary>
    public static GameInstall? FromExecutable(string executablePath)
    {
        if (!Path.GetFileName(executablePath).Equals(ExecutableName, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var bin = Path.GetDirectoryName(executablePath);
        if (bin is null || !Path.GetFileName(bin).Equals(BinFolder, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return FromChannelFolder(Path.GetDirectoryName(bin));
    }

    /// <summary>
    /// The install a folder the developer sets names: the channel's folder, or its <c>Bin64</c>
    /// folder, or the executable in it. Null when it is empty or names none of them.
    /// </summary>
    public static GameInstall? FromSetting(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var trimmed = Path.TrimEndingDirectorySeparator(path.Trim());
        if (Path.GetFileName(trimmed).EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return FromExecutable(trimmed);
        }

        return Path.GetFileName(trimmed).Equals(BinFolder, StringComparison.OrdinalIgnoreCase)
            ? FromChannelFolder(Path.GetDirectoryName(trimmed))
            : FromChannelFolder(trimmed);
    }

    private static GameInstall? FromChannelFolder(string? folder)
    {
        var channel = Path.GetFileName(folder);
        return folder is null || string.IsNullOrEmpty(channel) ? null : new GameInstall(folder, channel.ToUpperInvariant());
    }
}
