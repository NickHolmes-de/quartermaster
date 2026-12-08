using Mags.Game.Input;
using Mags.Logging;
using Mags.Voice;
using Mags.Voice.Audio;
using Mags.Voice.Buttons;

namespace Mags.Tests.Voice;

public sealed class PushToTalkTests : IDisposable
{
    private static readonly PushToTalkButtons Both = new(PushToTalkButton.Key(0x1D, extended: true), PushToTalkButton.Controller(0xBEEF, 0xCAFE, null, 5));

    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly FakeButtonReader _reader = new();
    private readonly FakeMicrophone _microphone = new();
    private readonly FakeChatMute _mute = new();
    private readonly TimerTime _time = new();
    private readonly FakeClipRecogniser _recogniser = new();
    private readonly PushToTalk _pushToTalk;

    public PushToTalkTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _pushToTalk = new PushToTalk(_reader, _microphone, _mute, _recogniser, _time, _log);
    }

    public void Dispose()
    {
        _pushToTalk.Dispose();
        _log.Dispose();
        _logText.Dispose();
    }

    [Fact]
    public async Task Press_HeldAndReleased_CapturesTheClipUntilTheRelease()
    {
        _pushToTalk.Start(Both);

        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Pressed);
        Assert.True(_microphone.IsOpen);
        _time.Advance(TimeSpan.FromMilliseconds(40));
        _microphone.Deliver(8_000, 16384);
        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Released);

        // Samples after the release never reach the clip.
        _microphone.Deliver(8_000);
        var clip = await _recogniser.Clip.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.False(_microphone.IsOpen);
        Assert.Equal(8_000, clip.Length);
        Assert.All(clip, sample => Assert.Equal(0.5f, sample));
        Assert.Contains("A shared press", _logText.ToString(), StringComparison.Ordinal);
        Assert.Contains("A clip of 500 ms, its first sample 40 ms after the press", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Pause_WhileReading_EndsThePressAndStopsReading()
    {
        _pushToTalk.Start(Both);
        _reader.Raise(PushToTalkMode.Private, ButtonEventKind.Pressed);
        Assert.True(_microphone.IsOpen);

        Assert.True(_pushToTalk.Pause());

        Assert.False(_reader.Reading);
        Assert.False(_microphone.IsOpen);
        Assert.Equal("Voice loading", _pushToTalk.Status.Text);
    }

    [Fact]
    public void Start_WhilePaused_ReadsNothingUntilResumed_WhichSaysItWasAsked()
    {
        Assert.False(_pushToTalk.Pause());

        Assert.False(_pushToTalk.Start(Both));
        Assert.False(_reader.Reading);
        Assert.Equal(0, _reader.Starts);

        Assert.True(_pushToTalk.Resume());
        Assert.False(_pushToTalk.Resume());
        Assert.True(_pushToTalk.Start(Both));
        Assert.True(_reader.Reading);
    }

    [Fact]
    public void Pause_AfterTheExit_ChangesNothing()
    {
        _pushToTalk.Dispose();

        Assert.False(_pushToTalk.Pause());
        Assert.False(_pushToTalk.Resume());
    }

    [Fact]
    public void Press_BeforeTheStartOrAfterTheExit_OpensNothing()
    {
        Assert.Equal("Voice loading", _pushToTalk.Status.Text);
        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Pressed);

        _pushToTalk.Start(Both);
        _pushToTalk.Dispose();
        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Pressed);

        Assert.Equal(0, _microphone.Opens);
        Assert.False(_reader.Reading);
        Assert.Contains("Push-to-talk stopped", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Status_WhileAMicrophoneOpenIsHeld_AnswersAtOnce()
    {
        _pushToTalk.Start(Both);
        using var opening = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        _microphone.Opening = () =>
        {
            opening.Set();
            release.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        };

        // A headset slow to wake holds the open on the reader's thread, under push-to-talk's lock.
        var press = Task.Run(() => _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Pressed), TestContext.Current.CancellationToken);
        Assert.True(opening.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        VoiceStatus? read = null;
        try
        {
            read = await Task.Run(() => _pushToTalk.Status, TestContext.Current.CancellationToken)
                .WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        }
        catch (TimeoutException)
        {
        }
        finally
        {
            release.Set();
        }

        await press.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.NotNull(read);
        Assert.True(read.Value.IsReady);
    }

    [Fact]
    public void Start_TheReaderFailsPartWay_LeavesNoReadingBehind()
    {
        _reader.FailPartWay = true;

        Assert.False(_pushToTalk.Start(Both));

        Assert.False(_reader.Reading);
        Assert.Equal("Voice: the push-to-talk buttons can't be read", _pushToTalk.Status.Text);
        Assert.Contains("Push-to-talk did not start, since the push-to-talk buttons can't be read", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Start_NoButtonPicked_SaysWhy()
    {
        Assert.False(_pushToTalk.Start(new PushToTalkButtons(null, null)));

        Assert.False(_reader.Reading);
        Assert.Equal("Voice: no push-to-talk button is picked", _pushToTalk.Status.Text);
    }

    [Fact]
    public void Start_TheSpeechToTextFails_SaysWhy_AndATryOnceFixedStarts()
    {
        _recogniser.Problem = new SpeechModelMissing();

        Assert.False(_pushToTalk.Start(Both));

        Assert.False(_reader.Reading);
        Assert.False(_pushToTalk.Status.IsReady);
        Assert.Equal("Voice: the speech model is not in the app's folder", _pushToTalk.Status.Text);

        _recogniser.Problem = null;
        Assert.True(_pushToTalk.Start(Both));
        Assert.True(_reader.Reading);
        Assert.Equal("Voice ready", _pushToTalk.Status.Text);
    }

    [Fact]
    public void Start_LoadsTheModelOnce_OtherButtonsKeepIt_AndTheExitFreesIt()
    {
        Assert.True(_pushToTalk.Start(Both));
        Assert.True(_pushToTalk.Start(new PushToTalkButtons(null, PushToTalkButton.Key(0x1E, extended: false))));

        Assert.Equal(1, _recogniser.Loads);
        Assert.True(_recogniser.Loaded);
        Assert.Null(_reader.Buttons?.Private);

        _pushToTalk.Dispose();

        Assert.False(_recogniser.Loaded);
        Assert.False(_pushToTalk.Start(Both));
        Assert.False(_reader.Reading);
    }

    [Fact]
    public void Start_TheReaderFails_SaysWhy_AndATryOnceFixedStarts()
    {
        _reader.FailToStart = true;

        Assert.False(_pushToTalk.Start(Both));

        Assert.False(_pushToTalk.Status.IsReady);
        Assert.Contains("Push-to-talk did not start, since the push-to-talk buttons can't be read", _logText.ToString(), StringComparison.Ordinal);

        _reader.FailToStart = false;
        Assert.True(_pushToTalk.Start(Both));
        Assert.Equal(1, _recogniser.Loads);
    }

    [Fact]
    public void Start_WithOtherButtonsWhileOneIsHeld_ClosesTheMicrophoneAndLetsTheMuteUp()
    {
        var events = Events();
        _pushToTalk.Start(Both);
        _reader.Raise(PushToTalkMode.Private, ButtonEventKind.Pressed);
        _microphone.Deliver(16_000);

        _pushToTalk.Start(Both);

        Assert.False(_microphone.IsOpen);
        Assert.False(_mute.IsDown);
        Assert.False(_recogniser.Clip.IsCompleted);
        Assert.Equal(["held", "Private Muted", "released"], events);
        Assert.True(_reader.Reading);
    }

    [Fact]
    public void Press_Private_PutsTheMuteKeyDownBeforeTheMicrophoneAndUpAfter()
    {
        var order = new List<string>();
        _microphone.Order = order;
        _mute.Order = order;
        _pushToTalk.Start(Both);

        _reader.Raise(PushToTalkMode.Private, ButtonEventKind.Pressed);
        _microphone.Deliver(1_000);
        _reader.Raise(PushToTalkMode.Private, ButtonEventKind.Released);

        Assert.Equal(["mute down", "microphone open", "microphone closed", "mute up"], order);
        Assert.Contains("A private press, with the mute key sent", _logText.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ChatMuteOutcome.Refused, "Voice: the chat's mute key can't be sent (Settings, Key Bindings)")]
    [InlineData(ChatMuteOutcome.BoundInGame, "Voice: the chat's mute key is bound in the game (Settings, Key Bindings)")]
    public void Press_PrivateWithTheMuteFailing_OpensNoMicrophone(ChatMuteOutcome outcome, string status)
    {
        _mute.Outcome = outcome;
        var events = Events();
        _pushToTalk.Start(Both);

        _reader.Raise(PushToTalkMode.Private, ButtonEventKind.Pressed);

        Assert.Equal(0, _microphone.Opens);
        Assert.Equal(status, _pushToTalk.Status.Text);

        // The button is said to be held before the press is dropped, so that the clip waits for the release.
        Assert.Equal(["held", "Private NotMuted", "CantMute"], events);

        // A shared press still works, and clears the problem.
        _reader.Raise(PushToTalkMode.Private, ButtonEventKind.Released);
        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Pressed);
        Assert.Equal(1, _microphone.Opens);
        Assert.Equal("Voice ready", _pushToTalk.Status.Text);
    }

    [Fact]
    public void Press_OtherButtonWhileOneIsHeld_IsIgnoredUntilTheFirstIsReleased()
    {
        var events = Events();
        _pushToTalk.Start(Both);

        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Pressed);
        _reader.Raise(PushToTalkMode.Private, ButtonEventKind.Pressed);

        Assert.Equal(1, _microphone.Opens);
        Assert.False(_mute.IsDown);
        Assert.Equal(["held", "Shared Open"], events);
    }

    [Fact]
    public void Press_TheMicrophoneFails_SaysNothingListens()
    {
        _microphone.Failure = new MicrophoneException(unchecked((int)0x80070005), denied: false);
        var events = Events();
        _pushToTalk.Start(Both);

        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Pressed);

        Assert.Equal(["held"], events);
    }

    [Fact]
    public void Press_TooShort_IsDroppedAndNothingRecognised()
    {
        _pushToTalk.Start(Both);

        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Pressed);
        _microphone.Deliver(3_000);
        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Released);

        Assert.False(_recogniser.Clip.IsCompleted);
        Assert.Contains("A clip of 187 ms was dropped as too short", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Press_HeldPastTheLimit_ClosesTheMicrophoneAndLetsTheMuteUp()
    {
        var events = Events();
        _pushToTalk.Start(Both);

        _reader.Raise(PushToTalkMode.Private, ButtonEventKind.Pressed);
        Assert.Equal(TimeSpan.FromSeconds(15), _time.LastDue);
        _microphone.Deliver(ClipBuffer.Capacity + 1_000);
        _time.FireAll();

        Assert.False(_microphone.IsOpen);
        Assert.False(_mute.IsDown);
        Assert.False(_recogniser.Clip.IsCompleted);
        Assert.Contains("A clip was cut at 15 s and dropped as too long", _logText.ToString(), StringComparison.Ordinal);

        // The release that follows ends nothing more.
        _reader.Raise(PushToTalkMode.Private, ButtonEventKind.Released);
        Assert.Equal(1, _microphone.Opens);
        Assert.Equal(["held", "Private Muted", "TooLong", "released"], events);
    }

    [Fact]
    public void Press_ReleasedOrTooShortOrEndedByTheExit_IsNotSaidToBeDropped()
    {
        var events = Events();
        _pushToTalk.Start(Both);

        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Pressed);
        _microphone.Deliver(1_000);
        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Released);
        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.Pressed);
        _pushToTalk.Dispose();

        Assert.DoesNotContain(events, e => e is "TooLong" or "CantMute");
    }

    [Theory]
    [InlineData(true, "Voice: microphone access is off in Windows' settings")]
    [InlineData(false, "Voice: the microphone is unavailable")]
    public void Press_TheMicrophoneFails_SaysWhyAndLetsTheMuteUp(bool denied, string status)
    {
        _microphone.Failure = new MicrophoneException(unchecked((int)0x80070005), denied);
        _pushToTalk.Start(Both);

        _reader.Raise(PushToTalkMode.Private, ButtonEventKind.Pressed);

        Assert.False(_mute.IsDown);
        Assert.Equal(status, _pushToTalk.Status.Text);
        Assert.Contains("The microphone failed: error 0x80070005", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheExit_WhileHeld_ClosesTheMicrophoneAndLetsTheMuteUp()
    {
        _pushToTalk.Start(Both);
        _reader.Raise(PushToTalkMode.Private, ButtonEventKind.Pressed);
        _microphone.Deliver(16_000);

        _pushToTalk.Dispose();
        _pushToTalk.Dispose();

        Assert.False(_microphone.IsOpen);
        Assert.False(_mute.IsDown);
        Assert.False(_recogniser.Clip.IsCompleted);
        Assert.Equal(0, _time.Pending);
        Assert.False(_reader.Reading);
    }

    [Fact]
    public void DeviceMissing_ShowsUntilItIsBack()
    {
        _pushToTalk.Start(Both);

        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.DeviceMissing);
        Assert.Equal("Voice: a push-to-talk button's device is missing", _pushToTalk.Status.Text);

        _reader.Raise(PushToTalkMode.Shared, ButtonEventKind.DeviceBack);
        Assert.Equal("Voice ready", _pushToTalk.Status.Text);
    }

    [Fact]
    public async Task Log_NamesNoKeyOrButton()
    {
        _pushToTalk.Start(Both);
        _reader.Raise(PushToTalkMode.Private, ButtonEventKind.Pressed);
        _microphone.Deliver(16_000);
        _reader.Raise(PushToTalkMode.Private, ButtonEventKind.Released);
        await _recogniser.Clip.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        var log = _logText.ToString();
        Assert.DoesNotContain("1D", log, StringComparison.Ordinal);
        Assert.DoesNotContain("BEEF", log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CAFE", log, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The <see cref="PushToTalk.Held"/> and <see cref="PushToTalk.Dropped"/> events, in the order raised.</summary>
    private List<string> Events()
    {
        var events = new List<string>();
        _pushToTalk.Held += held => events.Add(held ? "held" : "released");
        _pushToTalk.Dropped += why => events.Add(why.ToString());
        _pushToTalk.Listening += (mode, chat) => events.Add($"{mode} {chat}");
        return events;
    }
}
