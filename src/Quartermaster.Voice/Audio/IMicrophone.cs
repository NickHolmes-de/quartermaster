namespace Quartermaster.Voice.Audio;

/// <summary>Samples the microphone delivered: 16 kHz mono 16-bit, only for as long as the call lasts.</summary>
public delegate void SamplesHandler(ReadOnlySpan<short> samples);

/// <summary>
/// The microphone, opened at a press and closed at its release (docs/voice.md "The Audio"), so that a test stands in
/// for WASAPI.
/// </summary>
public interface IMicrophone
{
    /// <summary>
    /// Opens the microphone and starts the capture, which hands its samples to <paramref name="samples"/> on a thread of
    /// its own until the capture is disposed. Disposing it stops the capture and releases the microphone, and no
    /// sample is handed on once it returns.
    /// </summary>
    /// <exception cref="MicrophoneException">The microphone can't be opened.</exception>
    IDisposable Open(SamplesHandler samples);
}

/// <summary>The microphone can't be opened; <see cref="Exception.HResult"/> is Windows' error code, and nothing else is kept.</summary>
internal sealed class MicrophoneException : Exception
{
    public MicrophoneException()
    {
    }

    public MicrophoneException(string message)
        : base(message)
    {
    }

    public MicrophoneException(string message, Exception inner)
        : base(message, inner)
    {
    }

    public MicrophoneException(int errorCode, bool denied)
        : base(denied ? "Microphone access is off in Windows' settings." : "The microphone is unavailable.")
    {
        HResult = errorCode;
        Denied = denied;
    }

    /// <summary>Whether Windows' privacy settings deny the app the microphone.</summary>
    public bool Denied { get; }
}
