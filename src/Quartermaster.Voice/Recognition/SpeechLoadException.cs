namespace Quartermaster.Voice.Recognition;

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
