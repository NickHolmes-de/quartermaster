namespace Mags.Voice.Speaking;

/// <summary>
/// The voice that speaks dynamic text, Kokoro through sherpa-onnx (docs/voice-speaking.md "The Speaking Voice"), so that a test stands in for it.
/// Disposing it frees the model.
/// </summary>
public interface ISpeechSynthesis : IDisposable
{
    /// <summary>The samples' rate: 24 kHz for Kokoro.</summary>
    int SampleRate { get; }

    /// <summary>The words the voice knows, which every text is checked against before it is spoken.</summary>
    Lexicon Words { get; }

    /// <summary>
    /// Speaks one sentence prepared by <see cref="Lexicon.Prepare"/>, handing its mono samples between -1 and 1 to
    /// <paramref name="samples"/> as they are made. False from it stops the sentence.
    /// </summary>
    void Speak(string sentence, SampleSink samples);
}
