using Mags.Protocol;
using MagsUI.Link;
using MagsUI.Native;

namespace MagsUI.Overlay;

/// <summary>What a press of the overlay's hotkey did to the interactive mode.</summary>
internal enum ModeChange
{
    /// <summary>Nothing: the overlay is not shown.</summary>
    None,

    /// <summary>The mode opened.</summary>
    Opened,

    /// <summary>The mode closed, so that the window that was in front as it opened is made the foreground again.</summary>
    Closed,
}

/// <summary>
/// Whether the overlay follows a game, whether it is shown and whether its interactive mode is open (docs/overlay.md
/// "The Switch", "Being in Front" and "The Modes"), and whether the UI process has a reason left to run. The overlay
/// follows the game while the app says the switch is on and sends the game's process ID; it is shown while it follows
/// and the foreground window is the game's or one of the overlay's own. The interactive mode opens only at a press of
/// the hotkey while the overlay is shown, and closes at the next, as another window takes the front, as the game stops
/// and as the link ends (GAME-24). A UI started for the overlay waits for the app's first word on it, which the app
/// sends as the UI connects, before it ends. Used on the UI thread only.
/// </summary>
/// <param name="startedForOverlay">Whether the UI was started for the overlay alone (<c>--overlay</c>).</param>
internal sealed class OverlayFollower(bool startedForOverlay)
{
    private bool _awaiting = startedForOverlay;
    private bool _closing;
    private int? _gameProcess;
    private bool _inFront;
    private bool _interactive;

    // Whether the watch of the front could not be set for the game followed, so that the overlay shows nothing: without
    // it, the UI can't know when another window comes to the front (GAME-14).
    private bool _unwatched;

    // Whether one of the overlay's own windows has been in front since the mode opened, so that the game still in front
    // before the overlay's window is activated doesn't close the mode, but the game brought forward after it does.
    private bool _overlayHadFront;

    /// <summary>
    /// The game's process ID while the overlay follows it, which the front window's is compared with (GAME-14); null
    /// while it follows none.
    /// </summary>
    public int? GameProcess => _gameProcess;

    /// <summary>Whether the overlay follows a game, so that the front window is watched and the process stays.</summary>
    public bool Following => _gameProcess is not null;

    /// <summary>Whether the overlay is to be shown.</summary>
    public bool Shown => Following && _inFront;

    /// <summary>Whether the interactive mode is open: the overlay takes the mouse and the keyboard (ADR 0053).</summary>
    public bool Interactive => _interactive;

    /// <summary>
    /// Whether the overlay follows a game whose front window could not be watched, so that a press that opens nothing
    /// says why.
    /// </summary>
    public bool FrontUnwatched => Following && _unwatched;

    /// <summary>Whether the app asked the UI to close, so that no window opens again.</summary>
    public bool Closing => _closing;

    /// <summary>
    /// The app asked the UI to close, as before it applies an update: the overlay follows nothing for good, and the
    /// process ends once its window has closed, whatever the link does after.
    /// </summary>
    public void CloseAsked()
    {
        _closing = true;
        _awaiting = false;
        Follow(null);
    }

    /// <summary>
    /// The link changed state. A link that is not connected ends the following, and with it the interactive mode,
    /// since the switch and the game are the app's to say (GAME-24), and ends the wait for the app's first word.
    /// </summary>
    public void LinkChanged(LinkState state)
    {
        if (state.Value is not Connected)
        {
            _awaiting = false;
            Follow(null);
        }
    }

    /// <summary>The app sent the overlay's switch and the game it follows.</summary>
    public void AppSaid(AppMessage.OverlayState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        _awaiting = false;
        Follow(_closing || !state.On ? null : state.ProcessId);
    }

    /// <summary>
    /// The foreground window changed: whether it is the game's, or one of the overlay's own, which the watch works out
    /// from its process ID alone (GAME-23). The interactive mode closes as another window takes the front, the game's
    /// included once the overlay's own has had it, and leaves that window in front (GAME-24).
    /// </summary>
    public void FrontChanged(FrontWindow front)
    {
        _unwatched = false;
        _inFront = front.GameOrOverlay;
        if (!_interactive)
        {
            return;
        }

        if (front.Overlay)
        {
            _overlayHadFront = true;
        }
        else if (!front.Game || _overlayHadFront)
        {
            _interactive = false;
        }
    }

    /// <summary>
    /// The watch of the front window could not be set (docs/overlay.md "Being in Front"): the overlay is hidden, and its
    /// interactive mode closed, until a watch is set and says the game or the overlay is in front, since without one the
    /// UI can't hide it as another window comes to the front (GAME-14).
    /// </summary>
    public void WatchFailed()
    {
        _unwatched = true;
        _inFront = false;
        _interactive = false;
    }

    /// <summary>
    /// A press of the overlay's hotkey: opens the interactive mode while the overlay is shown, or closes it while it is
    /// open (GAME-24). A press while the overlay is not shown does nothing.
    /// </summary>
    public ModeChange HotkeyPressed()
    {
        if (_interactive)
        {
            _interactive = false;
            return ModeChange.Closed;
        }

        if (!Shown)
        {
            return ModeChange.None;
        }

        _interactive = true;
        _overlayHadFront = false;
        return ModeChange.Opened;
    }

    /// <summary>
    /// The mode just opened could not be drawn or take the front, as when Windows refused the overlay the foreground:
    /// it closes, leaving the focus where it is, so that no backdrop takes the clicks while the game keeps the keyboard.
    /// </summary>
    public void ModeRefused() => _interactive = false;

    /// <summary>
    /// Whether the process is to end: no window is open, the overlay follows no game, and the link has tried at least
    /// once and, when connected for a UI started for the overlay, the app has said whether it follows one; or the app
    /// asked the UI to close and no window is open.
    /// </summary>
    public bool NothingLeft(bool windowOpen, LinkState state) =>
        !windowOpen && !Following && (_closing || state switch
        {
            Reaching => false,
            Connected => !_awaiting,
            NotRunning or TurnedAway => true,
        });

    private void Follow(int? gameProcess)
    {
        if (gameProcess != _gameProcess)
        {
            _inFront = false;
            _interactive = false;
            _unwatched = false;
        }

        _gameProcess = gameProcess;
    }
}
