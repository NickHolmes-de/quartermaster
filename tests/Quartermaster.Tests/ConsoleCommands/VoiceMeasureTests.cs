using Quartermaster.ConsoleCommands;
using Quartermaster.Tests.Voice;
using Quartermaster.Voice;
using Quartermaster.Voice.Recognition;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Tests.ConsoleCommands;

public sealed class VoiceMeasureTests : IDisposable
{
    private readonly StringWriter _output = new();
    private readonly Gauge _gauge = new();
    private readonly List<string> _events = [];

    public void Dispose() => _output.Dispose();

    [Fact]
    public void Run_BothModels_PrintsEachFigureAndFreesThem()
    {
        var speech = new Loader("gear down");
        var voice = new FakeSynthesisLoader(new Lexicon(["mining", "made", "forty", "one", "thousand", "deploy", "landing", "gear"]), _events);

        var exit = Measure(speech, voice, clip: null);

        Assert.Equal(0, exit);
        var text = _output.ToString();
        Assert.Contains("Speech model: loaded in", text, StringComparison.Ordinal);
        Assert.Contains("Voice: loaded in", text, StringComparison.Ordinal);
        Assert.Contains("deploy_landing_gear matched 3 of 3", text, StringComparison.Ordinal);
        Assert.Contains("Speaking a sentence, 3 times", text, StringComparison.Ordinal);
        Assert.Contains("Release to the first spoken word", text, StringComparison.Ordinal);
        Assert.Contains("After freeing both", text, StringComparison.Ordinal);
        Assert.True(speech.Speech!.Disposed);
        Assert.True(voice.Voice!.Disposed);
    }

    [Fact]
    public void Run_NoVoiceButAClip_MeasuresTheSpeechAlone()
    {
        var voice = new FakeSynthesisLoader(new Lexicon([]), _events) { Present = false };

        var exit = Measure(new Loader("lights on"), voice, clip: new float[16_000]);

        Assert.Equal(0, exit);
        var text = _output.ToString();
        Assert.Contains("The voice can't be loaded", text, StringComparison.Ordinal);
        Assert.Contains("deploy_landing_gear matched 0 of 3", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Speaking a sentence", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_NoVoiceAndNoClip_Exits1()
    {
        var voice = new FakeSynthesisLoader(new Lexicon([]), _events) { Present = false };

        Assert.Equal(1, Measure(new Loader("gear down"), voice, clip: null));
        Assert.Contains("no clip to recognise", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Run_SpeechMissing_Exits1()
    {
        var voice = new FakeSynthesisLoader(new Lexicon([]), _events);

        Assert.Equal(1, Measure(new Loader(null), voice, clip: new float[16_000]));
        Assert.Contains("The speech-to-text can't be loaded", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Resample_TwentyFourToSixteen_KeepsTheLengthsRatio()
    {
        var samples = Enumerable.Range(0, 2_400).Select(i => i / 2_400f).ToList();

        var resampled = VoiceMeasure.Resample(samples, 24_000, 16_000);

        Assert.Equal(1_600, resampled.Length);
        Assert.Equal(0.5f, resampled[800], 3);
    }

    [Fact]
    public void Median_EvenAndOdd() =>
        Assert.Equal((2.0, 2.5), (VoiceMeasure.Median([3, 1, 2]), VoiceMeasure.Median([4, 1, 3, 2])));

    private int Measure(ISpeechLoader speech, ISynthesisLoader voice, float[]? clip) =>
        new VoiceMeasure(speech, voice, _gauge, TimeProvider.System, _ => _gauge.Cpu += TimeSpan.FromMilliseconds(1), _output)
            .Run(clip, TimeSpan.FromSeconds(1), repeats: 3);

    private sealed class Gauge : IProcessGauge
    {
        public TimeSpan Cpu { get; set; }

        public double WorkingSetMegabytes() => 20;

        public double PrivateMegabytes() => 10;

        public TimeSpan ProcessorTime() => Cpu;
    }

    /// <summary>A speech-to-text that hears the same text in every clip; with none, its model is missing.</summary>
    private sealed class Loader(string? heard) : ISpeechLoader
    {
        public FakeSpeechToText? Speech { get; private set; }

        public ISpeechToText Load()
        {
            if (heard is null)
            {
                throw new SpeechLoadException(new SpeechModelMissing(), "ggml-base.en.bin is missing");
            }

            Speech = new FakeSpeechToText();
            for (var i = 0; i < 10; i++)
            {
                Speech.Texts.Enqueue(heard);
            }

            return Speech;
        }
    }
}
