using Quartermaster.Text;

namespace Quartermaster.Reports;

/// <summary>
/// Cleans text from the game before the console prints it (GAME-13). A location, a contract's title or a faction can
/// be chosen by other players, so it must not be able to move the cursor, rewrite the screen, set the clipboard,
/// or hide or reorder what is shown.
/// </summary>
internal static class ConsoleText
{
    /// <summary>What an unsafe character is replaced with.</summary>
    public const char Replacement = '?';

    /// <summary>
    /// The text with every character of <see cref="UnsafeCharacters.All"/> replaced by <see cref="Replacement"/>. Text
    /// with none is returned as it is, so that the common case builds no new string.
    /// </summary>
    public static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var first = text.AsSpan().IndexOfAny(UnsafeCharacters.All);
        if (first < 0)
        {
            return text;
        }

        return string.Create(text.Length, (text, first), static (clean, state) =>
        {
            state.text.AsSpan().CopyTo(clean);
            var rest = clean[state.first..];
            int next;
            while ((next = rest.IndexOfAny(UnsafeCharacters.All)) >= 0)
            {
                rest[next] = Replacement;
                rest = rest[(next + 1)..];
            }
        });
    }
}
