using Quartermaster.Voice;

namespace Quartermaster.Tests.Voice;

public sealed class VoiceStatusTests
{
    private static VoiceStatus Of(VoiceStatus status) => status;

    [Fact]
    public void Line_VoiceOnWithNoProblem_IsItsText() =>
        Assert.Equal("Voice on", Of(new VoiceOn()).Line(keySet: true, keyRefused: false, clipsMissing: false, voiceMissing: false));

    [Fact]
    public void Line_VoiceOn_AddsEachNoteInOrder() =>
        Assert.Equal(
            "Voice on, answers off: no Anthropic key, clips missing, no speaking voice",
            Of(new VoiceOn()).Line(keySet: false, keyRefused: true, clipsMissing: true, voiceMissing: true));

    [Fact]
    public void Line_AKeyRefused_SaysSo() =>
        Assert.Equal(
            "Voice on, answers off: the Anthropic key was refused",
            Of(new VoiceOn()).Line(keySet: true, keyRefused: true, clipsMissing: false, voiceMissing: false));

    [Fact]
    public void Line_VoiceNotOn_HasNoNotes()
    {
        Assert.Equal("Voice off", Of(new VoiceOff()).Line(keySet: false, keyRefused: true, clipsMissing: true, voiceMissing: true));
        Assert.Equal(
            "Voice: the microphone is unavailable",
            Of(new MicrophoneUnavailable()).Line(keySet: false, keyRefused: false, clipsMissing: true, voiceMissing: false));
    }
}
