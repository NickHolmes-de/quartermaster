using Mags.Voice.Recognition;
using Mags.Voice.Speaking;

namespace Mags.Voice.Native;

/// <summary>
/// Loads Kokoro v1.0 through sherpa-onnx, after checking every file against its pin (DEV-13, docs/voice-speaking.md "The Speaking Voice"). The DLLs and
/// the game's lexicon are beside the executable, and Kokoro's files in the folder the player placed them in.
/// </summary>
/// <param name="libraryFolder">The executable's folder, where the DLLs and the game's lexicon ship.</param>
/// <param name="modelFolder">The folder the player placed Kokoro's files in.</param>
public sealed class SherpaLoader(string libraryFolder, string modelFolder) : ISynthesisLoader
{
    public bool FilesPresent() => SynthesisFiles.Present(libraryFolder, modelFolder);

    public ISpeechSynthesis Load()
    {
        SynthesisFiles.Check(libraryFolder, modelFolder);
        try
        {
            SherpaMethods.Bind(libraryFolder);
            return SherpaSynthesis.Load(libraryFolder, modelFolder);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            throw new SpeechLoadException(new SpeechModelFailed(), $"the voice's library failed to load: {e.GetType().Name}");
        }
    }
}
