namespace Quartermaster.Voice.Recognition;

/// <summary>Checks the speech-to-text's files and loads its model, as voice loads (docs/voice.md "Loading Voice").</summary>
public interface ISpeechLoader
{
    /// <exception cref="SpeechLoadException">A file is missing or fails its check, or the model can't be loaded.</exception>
    ISpeechToText Load();
}
