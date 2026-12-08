using Mags.Protocol.Text;

namespace Mags.Reports;

/// <summary>
/// Cleans text from the game before the console prints it (GAME-13). A location, a contract's title or a faction can
/// be chosen by other players, so it must not be able to move the cursor, rewrite the screen, set the clipboard,
/// or hide or reorder what is shown.
/// </summary>
internal static class ConsoleText
{
    /// <summary>What an unsafe character is replaced with.</summary>
    public const char Replacement = UnsafeCharacters.Replacement;

    /// <summary>
    /// The text with every character of <see cref="UnsafeCharacters.All"/> replaced by <see cref="Replacement"/>, through
    /// the one function the overlay cleans with too (<see cref="UnsafeCharacters.Replace"/>).
    /// </summary>
    public static string Clean(string? text) => UnsafeCharacters.Replace(text);
}
