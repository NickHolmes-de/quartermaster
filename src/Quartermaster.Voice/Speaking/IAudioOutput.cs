namespace Quartermaster.Voice.Speaking;

/// <summary>
/// The playback device the player picked, or Windows' default, through WASAPI in shared mode
/// (docs/voice-speaking.md "Where the App Speaks"), so that a test stands in for it.
/// </summary>
public interface IAudioOutput
{
    /// <summary>
    /// Plays on the device of <paramref name="device"/>'s ID from the next stream on, or on Windows' default for null or
    /// while that device is missing.
    /// </summary>
    void Use(string? device);

    /// <summary>Opens a stream of mono samples at <paramref name="sampleRate"/>; it plays as samples are written.</summary>
    /// <exception cref="AudioOutputException">The device can't be opened.</exception>
    IAudioStream Open(int sampleRate);
}

/// <summary>The playback device can't be opened; the error code alone says why.</summary>
internal sealed class AudioOutputException : Exception
{
    public AudioOutputException()
    {
    }

    public AudioOutputException(string message)
        : base(message)
    {
    }

    public AudioOutputException(string message, Exception inner)
        : base(message, inner)
    {
    }

    public AudioOutputException(int error)
        : base(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The playback device failed with 0x{error:X8}")) => HResult = error;
}
