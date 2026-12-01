using Quartermaster.Voice.Phrases;

namespace Quartermaster.Voice.Speaking;

/// <summary>A prerecorded clip: the name the code and the log know it by, and the words the voice records.</summary>
public sealed record Clip(string Name, string Words);

/// <summary>
/// Every fixed thing the app says, as a prerecorded clip, so that it plays at once (docs/voice.md "The Clips"): what
/// the player hears back, the callouts and the app's own phrases. A number is part of a clip's words, written out,
/// and a test checks that no clip holds a digit. The acknowledgement tone is no clip: the code makes it.
/// </summary>
public static class ClipTable
{
    /// <summary>The name of the acknowledgement tone, which <see cref="Tone"/> makes.</summary>
    public const string ToneName = "tone";

    /// <summary>The start of a destructive command's question's name.</summary>
    public const string QuestionPrefix = "confirm_";

    public static IReadOnlyList<Clip> All { get; } =
    [
        // What the player hears back (docs/voice.md "What the Player Hears").
        new("say_again", "Say again."),
        new("no_key", "No key for answers."),
        new("no_answer", "No answer came."),
        new("answers_paused", "Answers are paused for now."),
        new("couldnt_check", "I couldn't check that answer."),
        new("command_on_its_own", "Say the command on its own."),
        new("no_focus", "The game needs the focus."),
        new("not_bound", "That command has no key."),
        new("refused", "The game refused that."),
        new("no_game", "The game isn't running."),
        new("only_first_three", "Only the first three."),
        new("too_long", "Too long."),
        new("cant_mute", "Can't mute the chat."),
        new("cancelled", "Cancelled."),
        .. PhraseTable.Commands.Where(p => p.Destructive).Select(p => new Clip(QuestionPrefix + p.Name,$"{Capital(p.Phrase)}? Say confirm.")),

        // The callouts (docs/voice.md "The Callouts").
        new("hydrogen_ten_minutes", "Hydrogen for ten minutes at this burn."),
        new("hydrogen_five_minutes", "Hydrogen for five minutes at this burn."),
        new("hydrogen_two_minutes", "Hydrogen for two minutes at this burn."),
        new("hydrogen_not_enough", "Not enough hydrogen for this trip."),
        new("hydrogen_tight", "Hydrogen is tight for this trip."),
        new("quantum_not_enough", "Not enough quantum fuel for this trip."),
        new("quantum_tight", "Quantum fuel is tight for this trip."),

        // The app's own phrases (docs/voice.md "The App's Own Phrases").
        new("callouts_muted", "Callouts muted."),
        new("callouts_on", "Callouts on."),
    ];

    /// <summary>The clip of a name, or null when the table has none.</summary>
    public static Clip? Find(string name) => All.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    /// <summary>
    /// Whether the clip of a name is a destructive command's question, so that a system sound standing in for it, when
    /// it is missing, is the question's and not the warning's.
    /// </summary>
    public static bool IsQuestion(string name) => name.StartsWith(QuestionPrefix, StringComparison.Ordinal);

    private static string Capital(string phrase) => char.ToUpperInvariant(phrase[0]) + phrase[1..];
}

/// <summary>The acknowledgement tone: a short sine, made by the code, so that it needs no file (docs/voice.md "The Clips").</summary>
public static class Tone
{
    /// <summary>The tone's samples at <paramref name="sampleRate"/>: 120 ms at 880 Hz, faded in and out over 10 ms.</summary>
    public static float[] Samples(int sampleRate)
    {
        var count = sampleRate * 120 / 1000;
        var fade = sampleRate / 100;
        var samples = new float[count];
        for (var i = 0; i < count; i++)
        {
            var envelope = Math.Min(1.0, Math.Min(i, count - 1 - i) / (double)fade);
            samples[i] = (float)(0.25 * envelope * Math.Sin(2 * Math.PI * 880 * i / sampleRate));
        }

        return samples;
    }
}
