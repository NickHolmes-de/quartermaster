namespace Quartermaster.Ui.Link;

/// <summary>The window has not yet tried to reach the background app.</summary>
internal sealed record Reaching;

/// <summary>The handshake was made, and the connection is open.</summary>
internal sealed record Connected;

/// <summary>No background app answered; the window keeps trying.</summary>
internal sealed record NotRunning;

/// <summary>
/// The background app refused the window, with the protocol's own reason; the window stops trying, since a build that
/// differs stays different.
/// </summary>
internal sealed record TurnedAway(string Reason);

/// <summary>
/// Whether the window reached the background app (docs/app.md "The UI Executable"), and the sentence the window shows
/// for it.
/// </summary>
internal union LinkState(Reaching, Connected, NotRunning, TurnedAway)
{
    /// <summary>The sentence the window shows.</summary>
    public string Text => this switch
    {
        Reaching => "Reaching the background app…",
        Connected => "Connected to the background app.",
        NotRunning => "The background app is not running. Start Quartermaster, and this window connects to it.",
        TurnedAway { Reason: var reason } => $"The background app refused this window: {reason}.",
    };
}
