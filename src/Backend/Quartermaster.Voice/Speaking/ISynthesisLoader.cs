using Quartermaster.Voice.Recognition;

namespace Quartermaster.Voice.Speaking;

/// <summary>Checks the voice's files and loads its model, when dynamic text is first to be spoken (ADR 0015).</summary>
public interface ISynthesisLoader
{
    /// <summary>Whether every file is there, without reading them, so that loading voice can say one is missing.</summary>
    bool FilesPresent();

    /// <exception cref="SpeechLoadException">A file is missing or fails its check, or the model can't be loaded.</exception>
    ISpeechSynthesis Load();
}
