namespace Quartermaster.Voice.Recognition;

/// <summary>
/// What <see cref="PushToTalk"/> hands a clip to: loaded once as voice loads and freed at the app's exit, so that a test
/// stands in for the speech-to-text and its matching.
/// </summary>
public interface IClipRecogniser
{
    /// <summary>Checks the files and loads the model; null when it is loaded, or else the problem that keeps push-to-talk from starting.</summary>
    VoiceStatus? Load();

    /// <summary>
    /// Recognises a clip, on a worker thread; the samples are valid only until it returns. <paramref name="releasedAt"/>
    /// is the button's release, as the clock's timestamp.
    /// </summary>
    void Recognise(ReadOnlyMemory<float> clip, long releasedAt);

    /// <summary>
    /// Frees the model now, or, while a clip is with it, once that clip is done, without waiting for it; that clip is
    /// then dropped, not handed on.
    /// </summary>
    void Unload();
}
