using System.Globalization;
using Quartermaster.Game.Input;
using Quartermaster.Logging;
using Quartermaster.Voice.Audio;
using Quartermaster.Voice.Buttons;
using Quartermaster.Voice.Recognition;

namespace Quartermaster.Voice;

/// <summary>A press that came to nothing, of which the player is told (docs/voice.md "What the Player Hears").</summary>
public enum PressDropped
{
    /// <summary>The clip was cut at 15 seconds and dropped.</summary>
    TooLong,

    /// <summary>A private press opened no microphone, since the mute key was refused or is bound in the game.</summary>
    CantMute,
}

/// <summary>
/// Voice switched on and off, and the push-to-talk presses while it is on (docs/voice.md "Switching Voice On and
/// Off", "Push-to-Talk", "The Audio"). The microphone is open only while a picked button is held, for at most 15
/// seconds (DATA-14); the samples go into one buffer in memory (DATA-18), and a clip long enough is handed to the
/// recogniser on a worker thread, after which the buffer is cleared. The recogniser's model is loaded at switch-on and
/// freed at switch-off, so that nothing of voice is loaded or runs while it is off. The log names a press's mode and a clip's length, never a key, a button or a sample (DATA-21).
/// </summary>
/// <remarks>
/// The reader's events arrive on its thread, the samples on the capture's, the limit on a timer's, and switching on
/// and off on the dispatcher, so that one lock guards the state. The capture is disposed outside it, since its thread
/// may be waiting on the lock with samples.
/// </remarks>
public sealed class PushToTalk : IDisposable
{
    /// <summary>A clip shorter than this is a button touched by mistake, and is dropped.</summary>
    public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(0.3);

    private readonly IButtonReader _reader;
    private readonly IMicrophone _microphone;
    private readonly IChatMute _mute;
    private readonly IClipRecogniser _recogniser;
    private readonly TimeProvider _time;
    private readonly AppLog _log;
    private readonly Lock _gate = new();

    // Changed under the lock, and published whole to _published, which is read without it, so that the frames, the
    // tray's menu and the tools never wait on a press, whose microphone open can take seconds.
    private VoiceStatus _status = new VoiceOff();
    private volatile PublishedStatus _published = new(new VoiceOff());
    private ClipBuffer? _buffer;

    // The mode whose button is held, the only one listened to until it is released; null while none is.
    private PushToTalkMode? _held;

    // Whether Held last said a button is held.
    private bool _heldRaised;

    // The press being captured: its mode, its capture, its limit, and when it began and its first sample came.
    private PushToTalkMode? _capturing;
    private IDisposable? _capture;
    private ITimer? _limit;
    private long _pressedAt;
    private long _firstSampleAt;

    // Whether the last clip is still with the speech-to-text, which holds the buffer until it is done.
    private bool _recognising;

    // Whether a press is being ended outside the lock, so that a new press can't put the mute key down before the
    // ending one lets it up.
    private bool _ending;

    // The modes whose button's device is missing, and the problem the last press had, if any.
    private readonly HashSet<PushToTalkMode> _missing = [];
    private VoiceStatus? _pressProblem;

    /// <param name="recogniser">Loaded at switch-on and freed at switch-off; takes each clip on a worker thread.</param>
    public PushToTalk(IButtonReader reader, IMicrophone microphone, IChatMute mute, IClipRecogniser recogniser, TimeProvider time, AppLog log)
    {
        _reader = reader;
        _microphone = microphone;
        _mute = mute;
        _recogniser = recogniser;
        _time = time;
        _log = log;
    }

    /// <summary>Raised on any thread when <see cref="Status"/> changes.</summary>
    public event Action? StatusChanged;

    /// <summary>
    /// Raised on the reader's thread when a push-to-talk button comes to be held, with true, or is no longer held,
    /// with false, so that nothing plays while one is (docs/voice.md "The Rules").
    /// </summary>
    public event Action<bool>? Held;

    /// <summary>
    /// Raised when a press comes to nothing that the player is told of: on the timer's thread for a clip cut at the
    /// limit, and on the reader's for a refused mute, after <see cref="Held"/> said the button is held, so that what
    /// the player hears waits for its release.
    /// </summary>
    public event Action<PressDropped>? Dropped;

    /// <summary>Voice's state, on any thread, without taking the lock.</summary>
    public VoiceStatus Status => _published.Status;

    /// <summary>
    /// Switches voice on with the buttons picked: allocates the buffer and starts reading the buttons. With no button
    /// picked, voice is left off and the status says why. False when it is left off.
    /// </summary>
    public bool SwitchOn(PushToTalkButtons buttons)
    {
        ArgumentNullException.ThrowIfNull(buttons);
        lock (_gate)
        {
            if (_status.IsOn)
            {
                return true;
            }

            if (!buttons.Picked().Any())
            {
                _log.Info("Voice was left off, since no push-to-talk button is picked");
                SetStatus(new NoButtonPicked());
                return false;
            }
        }

        // The files are checked and the model loaded outside the lock, since it takes a moment; the dispatcher is the
        // one thread that switches voice on and off.
        if (_recogniser.Load() is { } problem)
        {
            lock (_gate)
            {
                SetStatus(problem);
            }

            return false;
        }

        lock (_gate)
        {
            _buffer = new ClipBuffer();
            _missing.Clear();
            _pressProblem = null;
            _held = null;
            SetStatus(new VoiceOn());
        }

        try
        {
            _reader.Start(buttons, Changed);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _log.Error("Voice was left off, since the push-to-talk buttons can't be read", e);
            lock (_gate)
            {
                _buffer = null;
                SetStatus(new VoiceOff());
            }

            // Whatever the reader set up before it failed is undone, since SwitchOff does nothing while voice is off.
            _reader.StopReading();
            _recogniser.Unload();
            return false;
        }

        _log.Info("Voice switched on");
        return true;
    }

    /// <summary>
    /// Switches voice off: ends a press, closing the capture and letting the mute key up, stops reading the buttons,
    /// and frees the model and the buffer, without waiting for a clip being recognised, so that the dispatcher is
    /// never held up by it (docs/app.md "Shutting Down"). A press that comes meanwhile does nothing, since voice is off.
    /// </summary>
    public void SwitchOff()
    {
        bool wasOn;
        lock (_gate)
        {
            wasOn = _status.IsOn;
            SetStatus(new VoiceOff());
        }

        if (!wasOn)
        {
            return;
        }

        End(cut: false, dropped: true);
        _reader.StopReading();

        // The model is freed once a clip being recognised is done with it, and that clip's buffer is cleared by its
        // worker, since the clip is still in it.
        _recogniser.Unload();
        lock (_gate)
        {
            _held = null;
            if (!_recognising)
            {
                _buffer?.Clear();
            }

            _buffer = null;
        }

        RaiseHeld();
        _log.Info("Voice switched off");
    }

    public void Dispose() => SwitchOff();

    private void Changed(ButtonEvent change)
    {
        switch (change.Kind)
        {
            case ButtonEventKind.Pressed:
                var dropped = Press(change.Mode);
                RaiseHeld();
                if (dropped is { } why)
                {
                    Dropped?.Invoke(why);
                }

                break;
            case ButtonEventKind.Released:
                Release(change.Mode);
                RaiseHeld();
                break;
            case ButtonEventKind.DeviceMissing:
                lock (_gate)
                {
                    _missing.Add(change.Mode);
                    _log.Info("A push-to-talk button's device is missing");
                    SetStatus(OnStatus());
                }

                break;
            case ButtonEventKind.DeviceBack:
                lock (_gate)
                {
                    _missing.Remove(change.Mode);
                    _log.Info("A push-to-talk button's device is back");
                    SetStatus(OnStatus());
                }

                break;
        }
    }

    /// <summary>Starts a press's capture; <see cref="PressDropped.CantMute"/> when the mute key kept it from starting.</summary>
    private PressDropped? Press(PushToTalkMode mode)
    {
        lock (_gate)
        {
            if (!_status.IsOn || _held is not null)
            {
                return null;
            }

            _held = mode;
            if (_recognising || _ending || _buffer is not { } buffer)
            {
                _log.Info("A press was ignored, since the last clip is still being recognised");
                return null;
            }

            // The mute key goes down before the microphone opens, so that the chat never hears the command's start.
            if (mode == PushToTalkMode.Private)
            {
                var outcome = _mute.Down();
                if (outcome != ChatMuteOutcome.Sent)
                {
                    _log.Info(outcome == ChatMuteOutcome.BoundInGame
                        ? "A private press opened no microphone, since the mute key is bound in the game"
                        : "A private press opened no microphone, since the mute key was refused");
                    PressProblem(outcome == ChatMuteOutcome.BoundInGame ? new MuteKeyBound() : new MuteKeyRefused());
                    return PressDropped.CantMute;
                }
            }

            _log.Info(mode == PushToTalkMode.Private ? "A private press, with the mute key sent" : "A shared press");
            buffer.Clear();
            _pressedAt = _time.GetTimestamp();
            _firstSampleAt = 0;
            try
            {
                _capture = _microphone.Open(Samples);
            }
            catch (MicrophoneException e)
            {
                _log.Warning(string.Create(CultureInfo.InvariantCulture, $"The microphone failed: error 0x{e.HResult:X8}"));
                if (mode == PushToTalkMode.Private)
                {
                    _mute.Up();
                }

                PressProblem(e.Denied ? new MicrophoneDenied() : new MicrophoneUnavailable());
                return null;
            }

            _capturing = mode;
            _limit = _time.CreateTimer(_ => End(cut: true, dropped: false), null, ClipBuffer.Limit, Timeout.InfiniteTimeSpan);
            PressProblem(null);
            return null;
        }
    }

    private void Release(PushToTalkMode mode)
    {
        lock (_gate)
        {
            if (_held != mode)
            {
                return;
            }

            _held = null;
        }

        End(cut: false, dropped: false);
    }

    private void Samples(ReadOnlySpan<short> samples)
    {
        lock (_gate)
        {
            if (_capturing is null || _buffer is not { } buffer || samples.IsEmpty)
            {
                return;
            }

            if (_firstSampleAt == 0)
            {
                _firstSampleAt = _time.GetTimestamp();
            }

            buffer.Append(samples);
        }
    }

    /// <summary>
    /// Ends the press being captured, if one is: closes the microphone, then lets the mute key up, so that the chat
    /// never hears the command's end. A clip cut at the limit, one too short, or one ended by voice switching off is
    /// dropped, and the first raises <see cref="Dropped"/>; any other is handed to the speech-to-text.
    /// </summary>
    private void End(bool cut, bool dropped)
    {
        var releasedAt = _time.GetTimestamp();
        PushToTalkMode mode;
        IDisposable? capture;
        lock (_gate)
        {
            if (_capturing is not { } capturing)
            {
                return;
            }

            mode = capturing;
            capture = _capture;
            _capturing = null;
            _capture = null;
            _limit?.Dispose();
            _limit = null;
            _ending = true;
        }

        capture?.Dispose();
        if (mode == PushToTalkMode.Private)
        {
            _mute.Up();
        }

        var tooLong = false;
        lock (_gate)
        {
            _ending = false;
            if (_buffer is not { } buffer)
            {
                return;
            }

            var length = (long)buffer.Length.TotalMilliseconds;
            if (dropped)
            {
                buffer.Clear();
            }
            else if (cut)
            {
                _log.Info("A clip was cut at 15 s and dropped as too long");
                buffer.Clear();
                tooLong = true;
            }
            else if (buffer.Length < Shortest)
            {
                _log.Info(string.Create(CultureInfo.InvariantCulture, $"A clip of {length} ms was dropped as too short"));
                buffer.Clear();
            }
            else
            {
                var firstSample = (long)_time.GetElapsedTime(_pressedAt, _firstSampleAt).TotalMilliseconds;
                _log.Info(string.Create(CultureInfo.InvariantCulture, $"A clip of {length} ms, its first sample {firstSample} ms after the press"));
                _recognising = true;
                var clip = buffer.Clip;
                _ = Task.Run(() => Recognise(buffer, clip, releasedAt));
            }
        }

        // The button is still held at the cut, so that what the player hears waits for its release.
        if (tooLong)
        {
            Dropped?.Invoke(PressDropped.TooLong);
        }
    }

    private void Recognise(ClipBuffer buffer, ReadOnlyMemory<float> clip, long releasedAt)
    {
        try
        {
            _recogniser.Recognise(clip, releasedAt);
        }
        catch (Exception e)
        {
            _log.Error("Recognising a clip failed", e);
        }
        finally
        {
            lock (_gate)
            {
                buffer.Clear();
                _recognising = false;
            }
        }
    }

    /// <summary>Raises <see cref="Held"/> when whether a button is held has changed since it was last raised.</summary>
    private void RaiseHeld()
    {
        bool held;
        lock (_gate)
        {
            held = _held is not null;
            if (held == _heldRaised)
            {
                return;
            }

            _heldRaised = held;
        }

        Held?.Invoke(held);
    }

    private void PressProblem(VoiceStatus? problem)
    {
        _pressProblem = problem;
        SetStatus(OnStatus());
    }

    /// <summary>The status while voice is on: a missing device before the last press's problem.</summary>
    private VoiceStatus OnStatus() =>
        !_status.IsOn ? _status :
        _missing.Count > 0 ? new ButtonDeviceMissing() :
        _pressProblem ?? new VoiceOn();

    private void SetStatus(VoiceStatus status)
    {
        // Each case's text is its own, so that the same text is the same status.
        if (string.Equals(status.Text, _status.Text, StringComparison.Ordinal))
        {
            return;
        }

        _status = status;
        _published = new PublishedStatus(status);
        StatusChanged?.Invoke();
    }

    /// <summary>The status as one reference, so that a reader without the lock never sees half of one.</summary>
    private sealed record PublishedStatus(VoiceStatus Status);
}
