namespace Quartermaster.App;

/// <summary>
/// The folder every file the app writes is in, under the player's local application data
/// (docs/app-files.md "Where Its Files Live").
/// </summary>
internal static class AppFolder
{
    /// <summary>The folder's name in the local application data.</summary>
    public const string Name = "Quartermaster";

    /// <summary><c>%LOCALAPPDATA%\Quartermaster</c>.</summary>
    public static string Path { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Name);

    /// <summary>The name of the folder in it that the telemetry's definitions are cached in.</summary>
    public const string CacheName = "cache";

    /// <summary><c>%LOCALAPPDATA%\Quartermaster\cache</c>, where the telemetry's definitions are cached.</summary>
    public static string Cache => System.IO.Path.Combine(Path, CacheName);
}
