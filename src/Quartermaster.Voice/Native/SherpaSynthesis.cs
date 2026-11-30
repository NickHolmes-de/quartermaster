using System.Runtime.InteropServices;
using Quartermaster.Voice.Recognition;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Voice.Native;

/// <summary>
/// Loads Kokoro v1.0 through sherpa-onnx, after checking every file against its pin (DEV-13, ADR 0015). The DLLs and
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
            throw new SpeechLoadException(SpeechProblem.LoadFailed, $"the voice's library failed to load: {e.GetType().Name}");
        }
    }
}

/// <summary>
/// Kokoro v1.0 in fp32 with the <c>bf_isabella</c> voice, through sherpa-onnx on the CPU, as ADR 0015 decides: four
/// threads, Kokoro's British English lexicon with the game's beside it, and one sentence at a time. Its debug output is
/// off, and every word is looked up before it is handed over (<see cref="Lexicon.Prepare"/>), so that the library has
/// no word to name on its standard error (R14).
/// </summary>
/// <remarks>Not thread-safe: <see cref="Speaker"/> speaks one sentence at a time, on its own thread.</remarks>
internal sealed class SherpaSynthesis : ISpeechSynthesis
{
    /// <summary>The threads, on the CPU only, so that the GPU is left to the game.</summary>
    public static readonly int Threads = Math.Min(4, Environment.ProcessorCount);

    // Kept for the process's life, since the library calls it through the pointer.
    private static readonly SherpaMethods.ProgressCallback Progress = OnProgress;
    private static readonly nint ProgressPointer = Marshal.GetFunctionPointerForDelegate(Progress);

    private nint _tts;

    private SherpaSynthesis(nint tts, Lexicon words)
    {
        _tts = tts;
        SampleRate = SherpaMethods.SampleRate(tts);
        Words = words;
    }

    public int SampleRate { get; }

    public Lexicon Words { get; }

    /// <summary>Loads the voice from checked files, and reads the words of its two lexicons.</summary>
    /// <exception cref="SpeechLoadException">The voice refused its configuration.</exception>
    public static SherpaSynthesis Load(string libraryFolder, string modelFolder)
    {
        var kokoroLexicon = Path.Combine(modelFolder, SynthesisFiles.KokoroLexicon.Name);
        var gameLexicon = Path.Combine(libraryFolder, SynthesisFiles.GameLexicon);
        var strings = new List<nint>();
        nint Text(string value)
        {
            var pointer = Marshal.StringToCoTaskMemUTF8(value);
            strings.Add(pointer);
            return pointer;
        }

        try
        {
            var config = new SherpaMethods.TtsConfig
            {
                Model = new SherpaMethods.ModelConfig
                {
                    NumThreads = Threads,
                    Debug = 0,
                    Provider = Text("cpu"),
                    Kokoro = new SherpaMethods.KokoroConfig
                    {
                        Model = Text(Path.Combine(modelFolder, SynthesisFiles.Model.Name)),
                        Voices = Text(Path.Combine(modelFolder, SynthesisFiles.Voices.Name)),
                        Tokens = Text(Path.Combine(modelFolder, SynthesisFiles.Tokens.Name)),
                        Lexicon = Text($"{kokoroLexicon},{gameLexicon}"),
                        LengthScale = 1.0f,
                    },
                },
                MaxNumSentences = 1,
                SilenceScale = 0.2f,
            };
            var tts = SherpaMethods.CreateOfflineTts(config);
            if (tts == 0)
            {
                throw new SpeechLoadException(SpeechProblem.LoadFailed, "the voice's model failed to load");
            }

            try
            {
                return new SherpaSynthesis(tts, Lexicon.Read(kokoroLexicon, gameLexicon));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                SherpaMethods.DestroyOfflineTts(tts);
                throw new SpeechLoadException(SpeechProblem.ModelMissing, "a lexicon can't be read");
            }
        }
        finally
        {
            foreach (var pointer in strings)
            {
                Marshal.FreeCoTaskMem(pointer);
            }
        }
    }

    public void Speak(string sentence, Func<ReadOnlyMemory<float>, bool> samples)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        ObjectDisposedException.ThrowIf(_tts == 0, this);
        var config = new SherpaMethods.GenerationConfig { SilenceScale = 0.2f, Speed = 1.0f, Sid = SynthesisFiles.Speaker };
        var sink = new Sink(samples);
        var handle = GCHandle.Alloc(sink);
        try
        {
            var audio = SherpaMethods.GenerateWithConfig(_tts, sentence, config, ProgressPointer, GCHandle.ToIntPtr(handle));
            if (audio != 0)
            {
                SherpaMethods.DestroyGeneratedAudio(audio);
            }
            else if (!sink.Stopped && sink.Failure is null)
            {
                throw new InvalidOperationException("The voice failed to speak a sentence");
            }

            if (sink.Failure is { } failure)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
            }
        }
        finally
        {
            handle.Free();
            sink.Clear();
        }
    }

    public void Dispose()
    {
        if (_tts == 0)
        {
            return;
        }

        SherpaMethods.DestroyOfflineTts(_tts);
        _tts = 0;
    }

    private static int OnProgress(nint samples, int count, float progress, nint argument)
    {
        if (GCHandle.FromIntPtr(argument).Target is not Sink sink)
        {
            return 0;
        }

        // No exception may cross the library's frames, so one is kept and thrown once the call returns.
        try
        {
            return sink.Take(samples, count) ? 1 : 0;
        }
        catch (Exception e)
        {
            sink.Failure = e;
            return 0;
        }
    }

    /// <summary>Where one sentence's samples go, copied from the library's buffer, which is valid only during its call.</summary>
    private sealed class Sink(Func<ReadOnlyMemory<float>, bool> samples)
    {
        private float[] _buffer = [];

        /// <summary>What the samples' handler threw, thrown again once the library returns.</summary>
        public Exception? Failure { get; set; }

        /// <summary>Whether the handler asked the sentence to stop.</summary>
        public bool Stopped { get; private set; }

        public bool Take(nint pointer, int count)
        {
            if (count <= 0)
            {
                return true;
            }

            if (_buffer.Length < count)
            {
                _buffer = new float[count];
            }

            Marshal.Copy(pointer, _buffer, 0, count);
            Stopped = !samples(_buffer.AsMemory(0, count));
            return !Stopped;
        }

        public void Clear() => Array.Clear(_buffer);
    }
}
