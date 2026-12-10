namespace Mags.Voice.Recognition;

/// <summary>
/// The speech-to-text, loaded with the app (docs/voice.md "Loading Voice"), so that a test feeds made-up text in its place. Disposing
/// it frees the model.
/// </summary>
public interface ISpeechToText : IDisposable
{
    /// <summary>The text of a clip of 16 kHz mono samples between -1 and 1, in memory only (DATA-18).</summary>
    string Transcribe(ReadOnlySpan<float> samples);
}
