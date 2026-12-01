using Quartermaster.Text;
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

    // The clips' names, so that the code names a clip by a constant and never by a string of its own.
    public const string SayAgain = "say_again";
    public const string NoKey = "no_key";
    public const string NoAnswer = "no_answer";
    public const string AnswersPaused = "answers_paused";
    public const string CouldntCheck = "couldnt_check";
    public const string CommandOnItsOwn = "command_on_its_own";
    public const string NoFocus = "no_focus";
    public const string NotBound = "not_bound";
    public const string Refused = "refused";
    public const string NoGame = "no_game";
    public const string OnlyFirstThree = "only_first_three";
    public const string TooLong = "too_long";
    public const string CantMute = "cant_mute";
    public const string Cancelled = "cancelled";
    public const string HydrogenTenMinutes = "hydrogen_ten_minutes";
    public const string HydrogenFiveMinutes = "hydrogen_five_minutes";
    public const string HydrogenTwoMinutes = "hydrogen_two_minutes";
    public const string HydrogenNotEnough = "hydrogen_not_enough";
    public const string HydrogenTight = "hydrogen_tight";
    public const string QuantumNotEnough = "quantum_not_enough";
    public const string QuantumTight = "quantum_tight";
    public const string CalloutsMuted = "callouts_muted";
    public const string CalloutsOn = "callouts_on";

    /// <summary>The start of a destructive command's question's name, known only here.</summary>
    private const string QuestionPrefix = "confirm_";

    public static IReadOnlyList<Clip> All { get; } =
    [
        // What the player hears back (docs/voice.md "What the Player Hears").
        new(SayAgain, "Say again."),
        new(NoKey, "No key for answers."),
        new(NoAnswer, "No answer came."),
        new(AnswersPaused, "Answers are paused for now."),
        new(CouldntCheck, "I couldn't check that answer."),
        new(CommandOnItsOwn, "Say the command on its own."),
        new(NoFocus, "The game needs the focus."),
        new(NotBound, "That command has no key."),
        new(Refused, "The game refused that."),
        new(NoGame, "The game isn't running."),
        new(OnlyFirstThree, "Only the first three."),
        new(TooLong, "Too long."),
        new(CantMute, "Can't mute the chat."),
        new(Cancelled, "Cancelled."),
        .. PhraseTable.Commands.Where(p => p.Destructive).Select(p => new Clip(Question(p), $"{Sentence.Capital(p.Phrase)}? Say confirm.")),

        // The callouts (docs/voice.md "The Callouts").
        new(HydrogenTenMinutes, "Hydrogen for ten minutes at this burn."),
        new(HydrogenFiveMinutes, "Hydrogen for five minutes at this burn."),
        new(HydrogenTwoMinutes, "Hydrogen for two minutes at this burn."),
        new(HydrogenNotEnough, "Not enough hydrogen for this trip."),
        new(HydrogenTight, "Hydrogen is tight for this trip."),
        new(QuantumNotEnough, "Not enough quantum fuel for this trip."),
        new(QuantumTight, "Quantum fuel is tight for this trip."),

        // The app's own phrases (docs/voice.md "The App's Own Phrases").
        new(CalloutsMuted, "Callouts muted."),
        new(CalloutsOn, "Callouts on."),
    ];

    /// <summary>The clip of a name, or null when the table has none.</summary>
    public static Clip? Find(string name) => All.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    /// <summary>The name of a destructive command's question, such as <c>confirm_eject</c>.</summary>
    public static string Question(FixedPhrase command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return QuestionPrefix + command.Name;
    }

    /// <summary>
    /// Whether the clip of a name is a destructive command's question, so that a system sound standing in for it, when
    /// it is missing, is the question's and not the warning's.
    /// </summary>
    public static bool IsQuestion(string name) => name.StartsWith(QuestionPrefix, StringComparison.Ordinal);
}

/// <summary>The acknowledgement tone: a short sine, made by the code, so that it needs no file (docs/voice.md "The Clips").</summary>
public static class Tone
{
    /// <summary>The tone at the clips' rate, made once, since every acknowledgement plays the same samples.</summary>
    public static ReadOnlyMemory<float> AtClipRate { get; } = Samples(ClipFiles.SampleRate);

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
