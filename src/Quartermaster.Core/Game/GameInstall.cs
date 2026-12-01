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
        ArgumentNullException.ThrowIfNull(executablePath);
        return FromExecutable(executablePath.AsSpan());
    }

    /// <summary>The checks on spans of the path, so that only the folder and the channel are made strings.</summary>
    private static GameInstall? FromExecutable(ReadOnlySpan<char> executablePath)
    {
        if (!Path.GetFileName(executablePath).Equals(ExecutableName, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var bin = Path.GetDirectoryName(executablePath);
        if (bin.IsEmpty || !Path.GetFileName(bin).Equals(BinFolder, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return FromParent(bin);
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

        var trimmed = Path.TrimEndingDirectorySeparator(path.AsSpan().Trim());
        var name = Path.GetFileName(trimmed);
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return FromExecutable(trimmed);
        }

        return name.Equals(BinFolder, StringComparison.OrdinalIgnoreCase)
            ? FromParent(trimmed)
            : FromChannelFolder(trimmed, normalise: false);
    }

    /// <summary>The install whose channel's folder holds <paramref name="child"/>.</summary>
    private static GameInstall? FromParent(ReadOnlySpan<char> child) => FromChannelFolder(Path.GetDirectoryName(child), normalise: true);

    /// <param name="normalise">
    /// Whether the folder is written with its separators made Windows' own, as the string overload of
    /// <see cref="Path.GetDirectoryName(string)"/> writes a parent, and the span overload does not.
    /// </param>
    private static GameInstall? FromChannelFolder(ReadOnlySpan<char> folder, bool normalise)
    {
        var channel = Path.GetFileName(folder);
        if (folder.IsEmpty || channel.IsEmpty)
        {
            return null;
        }

        Span<char> upper = channel.Length <= 64 ? stackalloc char[channel.Length] : new char[channel.Length];
        channel.ToUpperInvariant(upper);
        return new GameInstall(normalise ? Normalised(folder) : new string(folder), new string(upper));
    }

    /// <summary>
    /// The folder as a string, made once when it is already in Windows' form, else through the string overload, which
    /// turns <c>/</c> into <c>\</c> and joins repeated separators.
    /// </summary>
    private static string Normalised(ReadOnlySpan<char> folder) =>
        folder.Contains('/') || (folder.Length > 2 && folder[2..].Contains(@"\\", StringComparison.Ordinal))
            ? Path.GetDirectoryName(Path.Join(folder, "_"))!
            : new string(folder);
}
