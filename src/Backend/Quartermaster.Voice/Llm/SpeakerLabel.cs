using System.Text.RegularExpressions;

namespace Quartermaster.Voice.Llm;

/// <summary>
/// The label an answer or a debrief sometimes opens with, naming its speaker as a script would ("Mags:", "Mags here.",
/// "This is Mags."), which is taken off before the text is spoken, so that the player hears Mags speak and never its
/// name as a label (docs/voice-llm.md "The Crew Member", #526).
/// </summary>
public static partial class SpeakerLabel
{
    /// <summary>The label <paramref name="text"/> opens with, without its markup, or null when it opens with none.</summary>
    public static string? At(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var match = Label().Match(text);
        return match.Success ? string.Concat(match.Value.Where(c => c is not ('*' or '_'))).Trim() : null;
    }

    /// <summary><paramref name="text"/> with the label it opens with taken off, or as it is when it opens with none.</summary>
    public static string Off(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text[Label().Match(text).Length..];
    }

    // "Mags" with a colon, or "Mags here" or "This is Mags" with a stop, a comma, a dash or a line break, with any bold
    // or italic markup around or between its words; never "Mags" alone, so that an answer such as "Mags keeps the
    // books." is left as it is.
    [GeneratedRegex(@"^[\s*_]*(?:Mags[\s*_]*:|(?:Mags[\s*_]+here|this[\s*_]+is[\s*_]+Mags)(?:[\s*_]*[.!,:;—–-]|[ \t*_]*\r?\n))[\s*_]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Label();
}
