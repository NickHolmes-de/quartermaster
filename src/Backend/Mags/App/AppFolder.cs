namespace Mags.App;

/// <summary>
/// The folder every file the app writes is in, under the player's local application data
/// (docs/app-files.md "Where Its Files Live").
/// </summary>
internal static class AppFolder
{
    /// <summary>The folder's name in the local application data.</summary>
    public const string Name = "Mags";

    /// <summary><c>%LOCALAPPDATA%\Mags</c>.</summary>
    public static string Path { get; } = InLocalAppData(Name);

    /// <summary><c>%LOCALAPPDATA%\Quartermaster</c>, the folder a build before the app was renamed wrote.</summary>
    public static string OldPath { get; } = InLocalAppData(OldName.Name);

    /// <summary>The name of the folder in it that the telemetry's definitions are cached in.</summary>
    public const string CacheName = "cache";

    /// <summary><c>%LOCALAPPDATA%\Mags\cache</c>, where the telemetry's definitions are cached.</summary>
    public static string Cache => System.IO.Path.Combine(Path, CacheName);

    private static string InLocalAppData(string name) =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name);
}
