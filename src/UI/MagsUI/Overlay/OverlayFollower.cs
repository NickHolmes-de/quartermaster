using Mags.Protocol;
using MagsUI.Link;

namespace MagsUI.Overlay;

/// <summary>
/// Whether the overlay follows a game and whether it is shown (docs/overlay.md "The Switch" and "Being in Front"), and
/// whether the UI process has a reason left to run. The overlay follows the game while the app says the switch is on
/// and sends the game's process ID; it is shown while it follows and the foreground window is the game's or one of
/// the overlay's own. A UI started for the overlay waits for the app's first word on it, which the app sends as the UI
/// connects, before it ends. Used on the UI thread only.
/// </summary>
/// <param name="startedForOverlay">Whether the UI was started for the overlay alone (<c>--overlay</c>).</param>
internal sealed class OverlayFollower(bool startedForOverlay)
{
    private bool _awaiting = startedForOverlay;
    private bool _closing;
    private int? _gameProcess;
    private bool _inFront;

    // Until the interactive mode is built (#623), a press of the hotkey hides and shows the overlay; it shows again as
    // the game it follows changes.
    private bool _hiddenByPress;

    /// <summary>
    /// The game's process ID while the overlay follows it, which the front window's is compared with (GAME-14); null
    /// while it follows none.
    /// </summary>
    public int? GameProcess => _gameProcess;

    /// <summary>Whether the overlay follows a game, so that the front window is watched and the process stays.</summary>
    public bool Following => _gameProcess is not null;

    /// <summary>Whether the overlay is to be shown.</summary>
    public bool Shown => Following && _inFront && !_hiddenByPress;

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
    /// The link changed state. A link that is not connected ends the following, since the switch and the game are the
    /// app's to say (GAME-24), and ends the wait for the app's first word.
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
    /// from its process ID alone (GAME-23).
    /// </summary>
    public void FrontChanged(bool gameOrOverlayInFront) => _inFront = gameOrOverlayInFront;

    /// <summary>
    /// A press of the overlay's hotkey: hides the overlay shown, or shows it again, while it follows a game that is in
    /// front, so that a press while another window is in front leaves nothing hidden to find later.
    /// </summary>
    public void HotkeyPressed()
    {
        if (Following && _inFront)
        {
            _hiddenByPress = !_hiddenByPress;
        }
    }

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
            _hiddenByPress = false;
            _inFront = false;
        }

        _gameProcess = gameProcess;
    }
}
