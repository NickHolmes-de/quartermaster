using Mags.Protocol.Text;

namespace Mags.Text;

/// <summary>
/// The bounds on text from the game (docs/voice-llm.md "Text From the Game"), in the one project every layer
/// references, so that the voice, the store of places and its extraction share one constant for each: a name the player
/// says or the app sends, and a place's description.
/// </summary>
public static class GameText
{
    /// <summary>
    /// The longest name: a name from the game longer than this is cut there when it is spoken or sent, and a name the
    /// player says longer than this is matched by <c>place_named</c> to nothing in the store.
    /// </summary>
    public const int LongestName = 64;

    /// <summary>The longest description of a place: the store keeps it so, and it is cut there again when it is sent.</summary>
    public const int LongestDescription = 300;

    /// <summary>
    /// <paramref name="text"/> with GAME-13's characters taken out (<see cref="UnsafeCharacters"/>), trimmed, and cut
    /// at <paramref name="longest"/> characters; empty for null.
    /// </summary>
    public static string Clean(string? text, int longest)
    {
        var clean = UnsafeCharacters.Remove(text).Trim();
        return clean.Length > longest ? clean[..longest] : clean;
    }
}
