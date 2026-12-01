using Quartermaster.Logging;
using Quartermaster.Voice.Phrases;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.App;

/// <summary>
/// The app's own phrases (docs/voice.md "The App's Own Phrases"), on the dispatcher: "mute callouts" silences the
/// callouts until "callouts on" or the game's stop, held in memory only, and each plays its clip; "debrief" and "debrief
/// session" ask <see cref="DebriefTriggers"/> for one.
/// </summary>
/// <param name="say">Queues what the player hears: the speaker's queue.</param>
/// <param name="requested">Asks for a debrief, of the session when true: <see cref="DebriefTriggers.Requested"/>.</param>
internal sealed class OwnPhrases(Callouts callouts, Action<Saying> say, Action<bool> requested, AppLog log)
{
    /// <summary>Carries out one of the app's own phrases.</summary>
    public void Said(WholePhraseKind kind)
    {
        switch (kind)
        {
            case WholePhraseKind.MuteCallouts:
                callouts.Muted = true;
                log.Info("The callouts were muted");
                say(new ClipSaying(ClipTable.CalloutsMuted));
                break;
            case WholePhraseKind.CalloutsOn:
                callouts.Muted = false;
                log.Info("The callouts' mute ended");
                say(new ClipSaying(ClipTable.CalloutsOn));
                break;
            case WholePhraseKind.Debrief:
                requested(false);
                break;
            case WholePhraseKind.DebriefSession:
                requested(true);
                break;
        }
    }
}
