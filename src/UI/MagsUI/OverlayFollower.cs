using MagsUI.Link;

namespace MagsUI;

/// <summary>
/// Whether the overlay is shown, as the background app holds it (docs/app.md "The UI Executable"), and whether the UI
/// process has a reason left to run. A UI started for the overlay waits for the app's first word on it, which the app
/// sends as the UI connects, before it ends. Used on the UI thread only.
/// </summary>
/// <param name="startedForOverlay">Whether the UI was started for the overlay alone (<c>--overlay</c>).</param>
internal sealed class OverlayFollower(bool startedForOverlay)
{
    private bool _awaiting = startedForOverlay;

    /// <summary>Whether the overlay is to be shown.</summary>
    public bool Shown { get; private set; }

    /// <summary>
    /// The link changed state. A link that is not connected hides the overlay, since its state is the app's, and ends
    /// the wait for the app's first word.
    /// </summary>
    public void LinkChanged(LinkState state)
    {
        if (state.Value is not Connected)
        {
            _awaiting = false;
            Shown = false;
        }
    }

    /// <summary>The app said whether the overlay is shown.</summary>
    public void AppSaid(bool shown)
    {
        _awaiting = false;
        Shown = shown;
    }

    /// <summary>
    /// Whether the process is to end: no window is open, the overlay is hidden, and the link has tried at least once
    /// and, when connected for a UI started for the overlay, the app has said whether to show it.
    /// </summary>
    public bool NothingLeft(bool windowOpen, LinkState state) =>
        !windowOpen && !Shown && state switch
        {
            Reaching => false,
            Connected => !_awaiting,
            NotRunning or TurnedAway => true,
        };
}
