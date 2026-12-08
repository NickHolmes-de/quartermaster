using Mags.Logging;
using Mags.Voice.Audio;

namespace Mags.Tests.Voice;

public sealed class PickedMicrophoneTests : IDisposable
{
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly PickedMicrophone _picked;
    private int _changes;

    public PickedMicrophoneTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _picked = new PickedMicrophone(_log);
        _picked.MissingChanged += () => _changes++;
    }

    public void Dispose()
    {
        _log.Dispose();
        _logText.Dispose();
    }

    [Fact]
    public void Opened_ThePickedOneMissing_SaysSoAndLogsItWithoutTheDevice()
    {
        _picked.Use("{desk}");

        _picked.Opened("{desk}", connected: false);

        Assert.True(_picked.Missing);
        Assert.Equal(1, _changes);
        Assert.Contains("The picked microphone is missing, so push-to-talk listens on Windows' default", _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("desk", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Opened_ThePickedOneBack_ClearsTheNote()
    {
        _picked.Use("{desk}");
        _picked.Opened("{desk}", connected: false);

        _picked.Opened("{desk}", connected: true);

        Assert.False(_picked.Missing);
        Assert.Equal(2, _changes);
        Assert.Contains("The picked microphone is back", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Opened_MissingTwice_RaisesAndLogsOnce()
    {
        _picked.Use("{desk}");

        _picked.Opened("{desk}", connected: false);
        _picked.Opened("{desk}", connected: false);

        Assert.Equal(1, _changes);
    }

    [Fact]
    public void Opened_NonePicked_IsNeverMissing()
    {
        _picked.Opened(null, connected: false);

        Assert.False(_picked.Missing);
        Assert.Equal(0, _changes);
    }

    [Fact]
    public void Opened_ForADevicePickedBefore_IsNotTaken()
    {
        _picked.Use("{desk}");
        _picked.Use("{headset}");

        // An open that started before the second pick.
        _picked.Opened("{desk}", connected: false);

        Assert.False(_picked.Missing);
        Assert.Equal("{headset}", _picked.Id);
    }

    [Fact]
    public void Use_AnotherDevice_ForgetsWhatWasMissing()
    {
        _picked.Use("{desk}");
        _picked.Opened("{desk}", connected: false);

        _picked.Use(null);

        Assert.False(_picked.Missing);
        Assert.Null(_picked.Id);
        Assert.Equal(2, _changes);
        Assert.Contains("Another microphone was picked in place of the missing one", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Use_TheSameDevice_KeepsTheNote()
    {
        _picked.Use("{desk}");
        _picked.Opened("{desk}", connected: false);

        _picked.Use("{desk}");

        Assert.True(_picked.Missing);
        Assert.Equal(1, _changes);
    }
}
