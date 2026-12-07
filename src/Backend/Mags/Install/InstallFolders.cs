namespace Mags.Install;

/// <summary>
/// The guard on the folders' split (docs/app-install.md "The Install", INSTALL-2): the player's data folder must be
/// apart from the folder the app is installed in, which an uninstall deletes whole.
/// </summary>
internal static class InstallFolders
{
    /// <summary>The name of Velopack's folder for the installed app, under the install's root.</summary>
    public const string CurrentName = "current";

    /// <summary>What the player is told when the folders overlap: why, with no path.</summary>
    public const string Refusal =
        "Mags can't start: its data folder and the folder it is installed in overlap, so uninstalling it would delete " +
        "your ledger and settings. Install Mags into a folder of its own, apart from its data.";

    /// <summary>
    /// The install's root: the parent of the executable's folder when that folder is Velopack's <c>current\</c>, and
    /// otherwise the executable's folder, as for a copy run from <c>artifacts/publish/</c>.
    /// </summary>
    public static string Root(string executableFolder)
    {
        var folder = Normalised(executableFolder);
        return string.Equals(Path.GetFileName(folder), CurrentName, StringComparison.OrdinalIgnoreCase)
            && Path.GetDirectoryName(folder) is { } parent
            ? parent
            : folder;
    }

    /// <summary>Whether the data folder is the install's root, is inside it, or holds it.</summary>
    public static bool Overlap(string dataFolder, string installRoot)
    {
        var data = Normalised(dataFolder);
        var root = Normalised(installRoot);
        return string.Equals(data, root, StringComparison.OrdinalIgnoreCase) || IsInside(data, root) || IsInside(root, data);
    }

    /// <summary>
    /// Checks the folders before the app writes anything: true when they are apart; otherwise tells the player why, through
    /// <paramref name="tell"/>, and returns false, so that the app exits.
    /// </summary>
    public static bool Check(string dataFolder, string executableFolder, Action<string> tell)
    {
        if (!Overlap(dataFolder, Root(executableFolder)))
        {
            return true;
        }

        tell(Refusal);
        return false;
    }

    private static bool IsInside(string inner, string outer)
    {
        var prefix = Path.EndsInDirectorySeparator(outer) ? outer : outer + Path.DirectorySeparatorChar;
        return inner.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalised(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
}
