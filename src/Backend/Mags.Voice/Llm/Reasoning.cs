using System.Text.RegularExpressions;
using Mags.Text;

namespace Mags.Voice.Llm;

/// <summary>
/// The model's reasoning about how to answer, which an answer sometimes opens with ("This is opinion, so no query is
/// needed, but I'll speak from what I know of the verse."), held back before it is spoken, so that the player hears
/// only what Mags says to them (docs/voice-llm.md "The Crew Member", #659). A sentence is reasoning when it names a
/// query or "the player", which Mags never says to the player, and holds no digit, so that a sentence that carries a
/// figure the player asked for is spoken even when it breaks the rule.
/// </summary>
public static partial class Reasoning
{
    /// <summary>Whether <paramref name="sentence"/> is the model's reasoning rather than what Mags says.</summary>
    public static bool Is(string sentence)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        return Words().IsMatch(sentence) && !sentence.Any(char.IsAsciiDigit);
    }

    /// <summary>
    /// What <paramref name="text"/> opens with as the model wrote it, read as the app reads an answer's opening
    /// (<c>SpokenAnswer</c>): each sentence until the first that is spoken, with any speaker's label taken off it, a
    /// sentence that was only a label or was reasoning read as the opening again.
    /// </summary>
    public static Opening At(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string? label = null;
        var held = new List<string>();
        foreach (var sentence in Sentence.Split(text))
        {
            label ??= SpeakerLabel.At(sentence);
            var said = SpeakerLabel.Off(sentence).Trim();
            if (said.Length > 0 && !Is(said))
            {
                break;
            }

            if (said.Length > 0)
            {
                held.Add(said);
            }
        }

        return new(label, held);
    }

    // "query" in any of its forms, and "the player", as whole words in any case: the prompt's words for the tool and for
    // who asks, which Mags, speaking to the player in the world, has no use for.
    [GeneratedRegex(@"\b(?:quer(?:y|ies|ying|ied)|the\s+player)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Words();
}

/// <summary>What an answer opens with as the model wrote it, which the app does not speak.</summary>
/// <param name="Label">The first label naming its speaker, without its markup; null when none (<see cref="SpeakerLabel"/>).</param>
/// <param name="Held">The sentences of reasoning held back, each without its label; empty when none.</param>
public sealed record Opening(string? Label, IReadOnlyList<string> Held);
