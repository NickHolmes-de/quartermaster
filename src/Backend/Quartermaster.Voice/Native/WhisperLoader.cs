using Quartermaster.Voice.Recognition;

namespace Quartermaster.Voice.Native;

/// <summary>
/// Loads <c>whisper.cpp</c> with the <c>base.en</c> model, after checking every file against its pin (DEV-13, ADR
/// 0013). The DLLs are beside the executable, and the model in the app's folder.
/// </summary>
/// <param name="libraryFolder">The executable's folder, where the DLLs ship.</param>
/// <param name="modelPath">Where the player placed the model.</param>
public sealed class WhisperLoader(string libraryFolder, string modelPath) : ISpeechLoader
{
    public ISpeechToText Load()
    {
        SpeechFiles.Check(libraryFolder, modelPath);
        try
        {
            WhisperMethods.Bind(libraryFolder);
            return WhisperSpeechToText.Load(libraryFolder, modelPath);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            // A DLL that is there and checked but won't load most often lacks the Visual C++ runtime.
            throw new SpeechLoadException(new SpeechModelFailed(), $"the library failed to load: {e.GetType().Name}");
        }
    }
}
