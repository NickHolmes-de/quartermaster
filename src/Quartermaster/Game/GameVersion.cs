using System.Diagnostics;

namespace Quartermaster.Game;

/// <summary>
/// The game's version, from the version resource of its executable in the file the detection found, never from
/// the process (docs/ledger.md "The File").
/// </summary>
internal static class GameVersion
{
    /// <summary>The version of <c>Bin64\StarCitizen.exe</c> in the install; null when it can't be read.</summary>
    public static string? Read(GameInstall? install)
    {
        if (install is null)
        {
            return null;
        }

        try
        {
            var info = FileVersionInfo.GetVersionInfo(Path.Combine(install.Folder, "Bin64", GameInstall.ExecutableName));
            return Clean(info.FileVersion ?? info.ProductVersion);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// The first word of a version string, if it is made only of digits, letters and dots, so that nothing but a
    /// version reaches the ledger.
    /// </summary>
    internal static string? Clean(string? text)
    {
        var word = text?.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return word is { Length: > 0 and <= 40 } && word.All(c => char.IsAsciiLetterOrDigit(c) || c == '.') ? word : null;
    }
}
