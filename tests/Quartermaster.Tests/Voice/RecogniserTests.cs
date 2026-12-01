using Quartermaster.Logging;
using Quartermaster.Voice;
using Quartermaster.Voice.Phrases;
using Quartermaster.Voice.Recognition;

namespace Quartermaster.Tests.Voice;

public sealed class RecogniserTests : IDisposable
{
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly FakeSpeechLoader _loader = new();
    private readonly TimerTime _time = new();
    private readonly List<Utterance> _heard = [];
    private readonly Recogniser _recogniser;

    public RecogniserTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _recogniser = new Recogniser(_loader, _heard.Add, _time, _log);
    }

    public void Dispose()
    {
        _log.Dispose();
        _logText.Dispose();
    }

    [Fact]
    public void Recognise_AFixedPhrase_GivesItsCommandAndLogsItsName()
    {
        Assert.Null(_recogniser.Load());
        _loader.Speech.Texts.Enqueue(" Deploy landing gear.");
        var released = _time.GetTimestamp();
        _time.Advance(TimeSpan.FromMilliseconds(240));

        _recogniser.Recognise(new float[16_000], released);

        var commands = Assert.IsType<HeardCommands>(Assert.Single(_heard).Value);
        Assert.Equal("deploy_landing_gear", Assert.Single(commands.Phrases).Name);
        Assert.Contains("Recognised 240 ms after the release, matched 240 ms after: parts 1, commands deploy_landing_gear", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Recognise_ANearMiss_HandsTheTextOnAndLogsNoWord()
    {
        _recogniser.Load();
        _loader.Speech.Texts.Enqueue("Deploy the zebrafish gear, then quokka.");

        var released = _time.GetTimestamp();
        _time.Advance(TimeSpan.FromMilliseconds(300));

        _recogniser.Recognise(new float[16_000], released);

        var unmatched = Assert.IsType<Unmatched>(Assert.Single(_heard).Value);
        Assert.Equal("Deploy the zebrafish gear, then quokka.", unmatched.Text);

        // The release goes with the text, so that the exchange is bounded from it.
        Assert.Equal(released, unmatched.ReleasedAt);
        var log = _logText.ToString();
        Assert.Contains("parts 2, matched nothing, handed on", log, StringComparison.Ordinal);
        Assert.DoesNotContain("zebrafish", log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("quokka", log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Deploy", log, StringComparison.Ordinal);
    }

    [Fact]
    public void Recognise_NoSpeech_IsDropped()
    {
        _recogniser.Load();
        _loader.Speech.Texts.Enqueue("[BLANK_AUDIO]");

        _recogniser.Recognise(new float[16_000], _time.GetTimestamp());

        Assert.IsType<NoSpeech>(Assert.Single(_heard).Value);
        Assert.Contains("no speech, dropped", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Unload_WhileAClipIsWithTheModel_ReturnsAtOnceDropsTheClipAndFreesTheModelAfterIt()
    {
        // A switch-off never waits for a clip (docs/app.md "Shutting Down"), and that clip is not carried out
        // (docs/voice.md "One Exchange").
        _recogniser.Load();
        var speech = _loader.Speech;
        speech.Texts.Enqueue(" Deploy landing gear.");
        var unloaded = false;
        var disposedDuring = true;
        speech.Transcribing = () =>
        {
            unloaded = Task.Run(_recogniser.Unload, TestContext.Current.CancellationToken).Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            disposedDuring = speech.Disposed;
        };

        _recogniser.Recognise(new float[16_000], _time.GetTimestamp());

        Assert.True(unloaded);
        Assert.False(disposedDuring);
        Assert.True(speech.Disposed);
        Assert.Empty(_heard);
        Assert.Contains("A clip recognised as voice switched off was dropped", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_WhileTheClipOfASwitchOffIsWithTheModel_KeepsTheModelAndStillDropsTheClip()
    {
        _recogniser.Load();
        var speech = _loader.Speech;
        speech.Texts.Enqueue(" Deploy landing gear.");
        speech.Transcribing = () =>
        {
            Task.Run(_recogniser.Unload, TestContext.Current.CancellationToken).Wait(TestContext.Current.CancellationToken);
            Task.Run(_recogniser.Load, TestContext.Current.CancellationToken).Wait(TestContext.Current.CancellationToken);
        };

        _recogniser.Recognise(new float[16_000], _time.GetTimestamp());

        Assert.Empty(_heard);
        Assert.False(speech.Disposed);
        Assert.Equal(1, _loader.Loads);
    }

    [Fact]
    public void Recognise_NotLoaded_DoesNothing()
    {
        _recogniser.Recognise(new float[16_000], _time.GetTimestamp());

        Assert.Empty(_heard);
    }

    [Theory]
    [InlineData("library", "Voice off: the speech-to-text's DLLs are missing")]
    [InlineData("model", "Voice off: the speech model is not in the app's folder")]
    [InlineData("check", "Voice off: a speech-to-text file failed its check")]
    [InlineData("load", "Voice off: the speech-to-text failed to load")]
    public void Load_AProblem_IsTheStatusThatLeavesVoiceOff(string why, string text)
    {
        _loader.Problem = why switch
        {
            "library" => new SpeechLibraryMissing(),
            "model" => new SpeechModelMissing(),
            "check" => new SpeechFileFailedCheck(),
            _ => new SpeechModelFailed(),
        };

        var status = _recogniser.Load();

        Assert.NotNull(status);
        Assert.False(status.Value.IsOn);
        Assert.Equal(text, status.Value.Text);
        Assert.Contains("Voice was left off, since the speech-to-text can't be loaded: ggml-base.en.bin is missing", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Unload_FreesTheModelOnce()
    {
        _recogniser.Load();
        var speech = _loader.Speech;

        _recogniser.Unload();
        _recogniser.Unload();

        Assert.True(speech.Disposed);
        Assert.Single(_logText.ToString().Split('\n'), line => line.Contains("The speech model was freed", StringComparison.Ordinal));

        // A second switch-on loads it again.
        Assert.Null(_recogniser.Load());
        Assert.Equal(2, _loader.Loads);
    }
}
