using Quartermaster.Voice.Recognition;

namespace Quartermaster.Voice.Speaking;

/// <summary>
/// The voice that speaks dynamic text, Kokoro through sherpa-onnx (ADR 0015), so that a test stands in for it.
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

/// <summary>
/// Takes a sentence's samples as the voice makes them, over the voice's own memory, so that none is copied: the span
/// is valid only during the call. False stops the sentence.
/// </summary>
public delegate bool SampleSink(ReadOnlySpan<float> samples);

/// <summary>Checks the voice's files and loads its model, when dynamic text is first to be spoken (ADR 0015).</summary>
public interface ISynthesisLoader
{
    /// <summary>Whether every file is there, without reading them, so that switching voice on can say one is missing.</summary>
    bool FilesPresent();

    /// <exception cref="SpeechLoadException">A file is missing or fails its check, or the model can't be loaded.</exception>
    ISpeechSynthesis Load();
}

/// <summary>
/// The voice's files, each pinned to its version and SHA-256 and checked before the first is loaded (DEV-13, ADR
/// 0015): sherpa-onnx's DLLs from release <see cref="Release"/>, which ship beside the executable, and Kokoro v1.0's
/// files, which the player places in <see cref="FolderName"/> in the app's folder. The game's lexicon ships beside the
/// executable as <see cref="GameLexicon"/>.
/// </summary>
public static class SynthesisFiles
{
    /// <summary>The sherpa-onnx release the DLLs come from, its <c>win-x64-shared-MT-Release</c> build.</summary>
    public const string Release = "2.0.3";

    /// <summary>The folder in the app's folder that the player places Kokoro's files in.</summary>
    public const string FolderName = "kokoro";

    /// <summary>The game's own lexicon, in Kokoro's symbols, beside the executable.</summary>
    public const string GameLexicon = "game-lexicon.txt";

    /// <summary>The voice: <c>bf_isabella</c>, speaker 22 of Kokoro v1.0, named once so that the clips and the answers match.</summary>
    public const int Speaker = 22;

    /// <summary>The voice's name, written into <c>clips.txt</c> with the model's hash.</summary>
    public const string VoiceName = "bf_isabella";

    /// <summary>The DLLs, loaded in this order, each one's imports finding the one before.</summary>
    public static IReadOnlyList<PinnedFile> Libraries { get; } =
    [
        new("onnxruntime.dll", "7f66f939a881baf4f46a2216496798edf4a1429878b646d12674aa62f27d8a25"),
        new("sherpa-onnx-c-api.dll", "db8966222b5304710acc1705665767633afba463d9be327c580e25e71ea603aa"),
    ];

    public static PinnedFile Model { get; } = new("model.onnx", "b40f62b166ac8164b0627ef48a0b358eda0985e272fb03ef5252e7206305da11");

    public static PinnedFile Voices { get; } = new("voices.bin", "1c5a5b983d3d50d8586d437a51f3faa2da7919ce76a013c081e65671a3447c29");

    public static PinnedFile Tokens { get; } = new("tokens.txt", "6ebb6bb288f20f3ae8d004d3c2ca27697da27c037d75e81a60e2a6a663f95425");

    public static PinnedFile KokoroLexicon { get; } = new("lexicon-gb-en.txt", "c4cbb37316f62210dff52718a7afcaae24f50c032cc75ab47ae67b831d1049e7");

    /// <summary>Kokoro's files, as the player places them in <see cref="FolderName"/>.</summary>
    public static IReadOnlyList<PinnedFile> ModelFiles { get; } = [Model, Voices, Tokens, KokoroLexicon];

    /// <summary>
    /// The archive Kokoro's files come in: sherpa-onnx's own <c>tts-models</c> release (#160), unpacked with Windows'
    /// <c>tar.exe</c>, of which only <see cref="ModelFiles"/> are kept, each checked against its own pin.
    /// </summary>
    public const string ArchiveAddress = "https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/kokoro-multi-lang-v1_0.tar.bz2";

    /// <summary>The folder in the archive that holds <see cref="ModelFiles"/>.</summary>
    public const string ArchiveFolder = "kokoro-multi-lang-v1_0";

    /// <summary>The archive's download, for <c>quartermaster setup</c>.</summary>
    public static PinnedDownload ArchiveDownload { get; } = new(
        new PinnedFile("kokoro-multi-lang-v1_0.tar.bz2", "60703707bc05ccd48d60e1eb723f38b07d6e474795a0b6a588d7220400e0f7a4"),
        new Uri(ArchiveAddress),
        349_886_476);

    /// <summary>Whether every DLL, every model file and the game's lexicon is there.</summary>
    public static bool Present(string libraryFolder, string modelFolder) =>
        Libraries.All(l => File.Exists(Path.Combine(libraryFolder, l.Name))) &&
        ModelFiles.All(m => File.Exists(Path.Combine(modelFolder, m.Name))) &&
        File.Exists(Path.Combine(libraryFolder, GameLexicon));

    /// <summary>Checks every DLL and model file against its pin, and that the game's lexicon is there.</summary>
    /// <exception cref="SpeechLoadException">A file is missing or is not the one pinned; the message names it by its pinned name.</exception>
    public static void Check(string libraryFolder, string modelFolder)
    {
        foreach (var library in Libraries)
        {
            SpeechFiles.Check(library, Path.Combine(libraryFolder, library.Name), new SpeechLibraryMissing());
        }

        foreach (var file in ModelFiles)
        {
            SpeechFiles.Check(file, Path.Combine(modelFolder, file.Name), new SpeechModelMissing());
        }

        if (!File.Exists(Path.Combine(libraryFolder, GameLexicon)))
        {
            throw new SpeechLoadException(new SpeechLibraryMissing(), $"{GameLexicon} is missing");
        }
    }
}
