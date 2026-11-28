using System.Globalization;
using System.Text;

namespace Quartermaster.Reports;

/// <summary>
/// Cleans text from the game before the console prints it (GAME-13). A location, a contract's title or a faction can
/// be chosen by other players, so it must not be able to move the cursor, rewrite the screen, set the clipboard
/// or reorder what is shown.
/// </summary>
internal static class ConsoleText
{
    /// <summary>What a control character is replaced with.</summary>
    public const char Replacement = '?';

    /// <summary>
    /// The text with every control character (Unicode category Cc, which holds the escape character and the C1
    /// controls), every bidirectional control, and the line and paragraph separators replaced.
    /// </summary>
    public static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var clean = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            clean.Append(IsUnsafe(character) ? Replacement : character);
        }

        return clean.ToString();
    }

    private static bool IsUnsafe(char character) =>
        CharUnicodeInfo.GetUnicodeCategory(character) is UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
        || character is '؜' or '‎' or '‏'
        || character is >= '‪' and <= '‮'
        || character is >= '⁦' and <= '⁩';
}
