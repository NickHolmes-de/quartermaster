using Mags.App.Actions;
using Mags.ConsoleCommands;
using Mags.Logging;
using Mags.Protocol;
using Mags.Voice.Speaking;

namespace Mags.App;

/// <summary>
/// The Audio page's actions (docs/voice-speaking.md "The Clips"): the clips made and the test
/// speech spoken on the speaker's thread, with the speaking voice it holds, so that no second copy of the voice is
/// loaded, and on the device the app speaks on. Each is refused while the voice is not loaded, as the silent mode is
/// named when it is why, and the test speech whenever the silent mode is on. Called on the dispatcher.
/// </summary>
/// <param name="send">Sends a message to the connected window, if one is.</param>
internal sealed class SpeakingActions(Speaker speaker, ActionRunner runner, Action<AppMessage> send, AppLog log)
{
    /// <summary>
    /// Makes the stale clips, as <c>voice clips</c> does through the same code: an action that runs to its end when the
    /// window goes, with the share made as its progress; a cancel stops after the clip being made.
    /// </summary>
    public void MakeClips()
    {
        if (Refused(ActionKind.MakeClips))
        {
            return;
        }

        runner.Start(new AppAction(
            ActionKind.MakeClips,
            WhenWindowGoes.RunOn,
            async (progress, token) => Outcome(await speaker.MakeClipsAsync(share => progress.Report(new ActionStep.Share(share)), token))));
    }

    /// <summary>
    /// Plays a clip and speaks the made-up answer, as <c>voice test-speech</c> does: an action cancelled when the window
    /// goes, which stops it at once. Refused in the silent mode whatever is loaded, so that the mode makes no sound
    /// (docs/voice.md "The Silent Mode").
    /// </summary>
    public void TestSpeech()
    {
        if (Refused(ActionKind.TestSpeech, whileSilent: true))
        {
            return;
        }

        runner.Start(new AppAction(
            ActionKind.TestSpeech,
            WhenWindowGoes.Cancel,
            async (_, token) => Outcome(await speaker.TestSpeechAsync(VoiceCommand.TestAnswer, token))));
    }

    /// <summary>The work's end as the action's outcome.</summary>
    public static ActionOutcome Outcome(SpeakerWorkEnd end) => end switch
    {
        SpeakerWorkEnd.Done => ActionOutcome.Done,
        SpeakerWorkEnd.Cancelled or SpeakerWorkEnd.Stopped => ActionOutcome.Cancelled,
        _ => ActionOutcome.Failed,
    };

    /// <summary>
    /// Whether <paramref name="kind"/> is refused, and the window told why: in the silent mode, when it refuses
    /// <paramref name="whileSilent"/> or no voice is loaded, since the mode loads none; else while the speaking voice is
    /// not loaded.
    /// </summary>
    private bool Refused(ActionKind kind, bool whileSilent = false)
    {
        var loaded = speaker.VoiceLoaded;
        if (speaker.Silent && (whileSilent || !loaded))
        {
            log.Info($"The action {kind} was refused, since the silent mode is on");
            send(new AppMessage.ActionRefused(kind, ActionRefusal.SilentMode));
            return true;
        }

        if (loaded)
        {
            return false;
        }

        log.Info($"The action {kind} was refused, since the speaking voice is not loaded");
        send(new AppMessage.ActionRefused(kind, ActionRefusal.VoiceNotLoaded));
        return true;
    }
}