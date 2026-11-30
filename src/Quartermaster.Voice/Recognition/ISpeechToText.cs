namespace Quartermaster.Voice.Recognition;

/// <summary>
/// The speech-to-text, loaded while voice is on (ADR 0013), so that a test feeds made-up text in its place. Disposing
/// it frees the model.
/// </summary>
public interface ISpeechToText : IDisposable
{
    /// <summary>The text of a clip of 16 kHz mono samples between -1 and 1, in memory only (DATA-18).</summary>
    string Transcribe(ReadOnlySpan<float> samples);
}

/// <summary>Checks the speech-to-text's files and loads its model, at each switch-on (docs/voice.md "Switching Voice On and Off").</summary>
public interface ISpeechLoader
{
    /// <exception cref="SpeechLoadException">A file is missing or fails its check, or the model can't be loaded.</exception>
    ISpeechToText Load();
}

/// <summary>Why the speech-to-text can't be loaded, each a reason voice is left off.</summary>
public enum SpeechProblem
{
    /// <summary>A pinned DLL is not beside the executable.</summary>
    LibraryMissing,

    /// <summary>The model is not in the app's folder.</summary>
    ModelMissing,

    /// <summary>A DLL or the model is not the one pinned (DEV-13).</summary>
    FileFailedCheck,

    /// <summary>The library or the model failed to load, as when the Visual C++ runtime is missing.</summary>
    LoadFailed,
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

    public SpeechProblem Problem { get; }
}
