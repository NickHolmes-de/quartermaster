using System.Runtime.InteropServices;

namespace Mags.Voice.Native;

/// <summary>
/// The calls into sherpa-onnx's C API, release 2.0.3 (docs/voice-speaking.md "The Speaking Voice"), source-generated with <c>LibraryImport</c> so that
/// they need no reflection under NativeAOT, and bound by <see cref="NativeLibraries"/> to the DLLs beside the
/// executable once their pins are checked. The structs are the header's <c>c-api.h</c>, field for field, so that they
/// can be passed by pointer; a test checks their sizes and the offsets of the fields set. Every string is UTF-8.
/// </summary>
internal static partial class SherpaMethods
{
    public const string OnnxRuntime = "onnxruntime";
    public const string CApi = "sherpa-onnx-c-api";

    /// <summary>Loads onnxruntime, then sherpa-onnx's C API, which imports it, from <paramref name="folder"/>.</summary>
    public static void Bind(string folder) => NativeLibraries.Load(folder, OnnxRuntime, CApi);

    /// <summary><c>SherpaOnnxOfflineTtsVitsModelConfig</c>, 56 bytes on x64.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct VitsConfig
    {
        public nint Model;
        public nint Lexicon;
        public nint Tokens;
        public nint DataDir;
        public float NoiseScale;
        public float NoiseScaleW;
        public float LengthScale;
        public nint DictDir;
    }

    /// <summary><c>SherpaOnnxOfflineTtsMatchaModelConfig</c>, 56 bytes on x64.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct MatchaConfig
    {
        public nint AcousticModel;
        public nint Vocoder;
        public nint Lexicon;
        public nint Tokens;
        public nint DataDir;
        public float NoiseScale;
        public float LengthScale;
        public nint DictDir;
    }

    /// <summary><c>SherpaOnnxOfflineTtsKokoroModelConfig</c>, 64 bytes on x64.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct KokoroConfig
    {
        public nint Model;
        public nint Voices;
        public nint Tokens;
        public nint DataDir;
        public float LengthScale;
        public nint DictDir;

        /// <summary>One or more lexicon files, separated by commas.</summary>
        public nint Lexicon;
        public nint Lang;
    }

    /// <summary><c>SherpaOnnxOfflineTtsKittenModelConfig</c>, 48 bytes on x64.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct KittenConfig
    {
        public nint Model;
        public nint Voices;
        public nint Tokens;
        public nint DataDir;
        public float LengthScale;
        public nint Lexicon;
    }

    /// <summary><c>SherpaOnnxOfflineTtsZipvoiceModelConfig</c>, 64 bytes on x64.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ZipvoiceConfig
    {
        public nint Tokens;
        public nint Encoder;
        public nint Decoder;
        public nint Vocoder;
        public nint DataDir;
        public nint Lexicon;
        public float FeatScale;
        public float TShift;
        public float TargetRms;
        public float GuidanceScale;
    }

    /// <summary><c>SherpaOnnxOfflineTtsPocketModelConfig</c>, 64 bytes on x64.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PocketConfig
    {
        public nint LmFlow;
        public nint LmMain;
        public nint Encoder;
        public nint Decoder;
        public nint TextConditioner;
        public nint VocabJson;
        public nint TokenScoresJson;
        public int VoiceEmbeddingCacheCapacity;
    }

    /// <summary><c>SherpaOnnxOfflineTtsSupertonicModelConfig</c>, 56 bytes on x64.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct SupertonicConfig
    {
        public nint DurationPredictor;
        public nint TextEncoder;
        public nint VectorEstimator;
        public nint Vocoder;
        public nint TtsJson;
        public nint UnicodeIndexer;
        public nint VoiceStyle;
    }

    /// <summary><c>SherpaOnnxOfflineTtsModelConfig</c>, 424 bytes on x64.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ModelConfig
    {
        public VitsConfig Vits;
        public int NumThreads;

        /// <summary>Kept at 0, so that the library prints nothing of the text (R14).</summary>
        public int Debug;
        public nint Provider;
        public MatchaConfig Matcha;
        public KokoroConfig Kokoro;
        public KittenConfig Kitten;
        public ZipvoiceConfig Zipvoice;
        public PocketConfig Pocket;
        public SupertonicConfig Supertonic;
    }

    /// <summary><c>SherpaOnnxOfflineTtsConfig</c>, 456 bytes on x64.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct TtsConfig
    {
        public ModelConfig Model;
        public nint RuleFsts;
        public int MaxNumSentences;
        public nint RuleFars;
        public float SilenceScale;
    }

    /// <summary><c>SherpaOnnxGenerationConfig</c>, 104 bytes on x64.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct GenerationConfig
    {
        public float SilenceScale;
        public float Speed;
        public int Sid;
        public nint ReferenceAudio;
        public int ReferenceAudioLen;
        public int ReferenceSampleRate;
        public nint ReferenceText;
        public int NumSteps;
        public nint Extra;
        public nint PhonemeCodepoints;
        public nint PhonemeCodepointsLens;
        public int PhonemeCodepointsNumSentences;
        public nint Tokens;
        public nint TokensLens;
        public int TokensNumSentences;
    }

    /// <summary>
    /// <c>SherpaOnnxGeneratedAudioProgressCallbackWithArg</c>: <c>int32_t (*)(const float *, int32_t, float, void *)</c>.
    /// It returns 1 to go on, and 0 to stop.
    /// </summary>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int ProgressCallback(nint samples, int count, float progress, nint argument);

    /// <summary>A new voice, or 0 when its configuration is refused.</summary>
    [LibraryImport(CApi, EntryPoint = "SherpaOnnxCreateOfflineTts")]
    public static partial nint CreateOfflineTts(in TtsConfig config);

    [LibraryImport(CApi, EntryPoint = "SherpaOnnxDestroyOfflineTts")]
    public static partial void DestroyOfflineTts(nint tts);

    [LibraryImport(CApi, EntryPoint = "SherpaOnnxOfflineTtsSampleRate")]
    public static partial int SampleRate(nint tts);

    /// <summary>The speech of a text, its samples handed to the callback as they are made; 0 on an error.</summary>
    [LibraryImport(CApi, EntryPoint = "SherpaOnnxOfflineTtsGenerateWithConfig", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint GenerateWithConfig(nint tts, string text, in GenerationConfig config, nint callback, nint argument);

    [LibraryImport(CApi, EntryPoint = "SherpaOnnxDestroyOfflineTtsGeneratedAudio")]
    public static partial void DestroyGeneratedAudio(nint audio);
}
