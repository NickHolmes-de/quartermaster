namespace Quartermaster.App;

/// <summary>
/// The folder every file the app writes is in, under the player's local application data
/// (docs/app.md "Where Its Files Live").
/// </summary>
internal static class AppFolder
{
    /// <summary>The folder's name in the local application data.</summary>
    public const string Name = "Quartermaster";

    /// <summary><c>%LOCALAPPDATA%\Quartermaster</c>.</summary>
    public static string Path { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Name);
}
