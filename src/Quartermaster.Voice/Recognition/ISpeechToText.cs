namespace Quartermaster.Voice.Recognition;

/// <summary>
/// The speech-to-text, loaded with the app (ADR 0030), so that a test feeds made-up text in its place. Disposing
/// it frees the model.
/// </summary>
public interface ISpeechToText : IDisposable
{
    /// <summary>The text of a clip of 16 kHz mono samples between -1 and 1, in memory only (DATA-18).</summary>
    string Transcribe(ReadOnlySpan<float> samples);
}

/// <summary>Checks the speech-to-text's files and loads its model, as voice loads (docs/voice.md "Loading Voice").</summary>
public interface ISpeechLoader
{
    /// <exception cref="SpeechLoadException">A file is missing or fails its check, or the model can't be loaded.</exception>
    ISpeechToText Load();
}

/// <summary>
/// Why the speech can't be loaded, each the <see cref="VoiceStatus"/> that keeps push-to-talk from starting: a pinned
/// DLL not beside the executable, the model not in the app's folder, a file that is not the one pinned (DEV-13), or the
/// library or the model failing to load, as when the Visual C++ runtime is missing. A new reason is a compile error
/// until the status has a text for it.
/// </summary>
public union SpeechProblem(SpeechLibraryMissing, SpeechModelMissing, SpeechFileFailedCheck, SpeechModelFailed)
{
    /// <summary>The status that names it on the tray's voice line.</summary>
    public VoiceStatus Status => this switch
    {
        SpeechLibraryMissing missing => missing,
        SpeechModelMissing missing => missing,
        SpeechFileFailedCheck failed => failed,
        SpeechModelFailed failed => failed,
    };
}

/// <summary>The speech-to-text can't be loaded; the message names a pinned file at most, never a path.</summary>
public sealed class SpeechLoadException : Exception
{
    public SpeechLoadException()
    {
    }

    public SpeechLoadException(string message)
        : base(message)
    {
    }

    public SpeechLoadException(string message, Exception inner)
        : base(message, inner)
    {
    }

    public SpeechLoadException(SpeechProblem problem, string message)
        : base(message)
    {
        Problem = problem;
    }

    /// <summary>Why, as the status the tray names; a failure to load when no reason was given.</summary>
    public SpeechProblem Problem { get; } = new SpeechModelFailed();
}
