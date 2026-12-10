using Mags.Protocol;

namespace MagsUI.Link;

/// <summary>The window has not yet tried to reach the background app.</summary>
internal sealed record Reaching;

/// <summary>The handshake was made, and the connection is open.</summary>
internal sealed record Connected;

/// <summary>No background app answered; the window keeps trying.</summary>
internal sealed record NotRunning;

/// <summary>
/// The background app refused the window, or a pipe of its name was another account's, with the
/// <paramref name="Reason"/> and the app's protocol <paramref name="AppVersion"/> where it is known; the window stops
/// trying, since a build that differs stays different.
/// </summary>
internal sealed record TurnedAway(RefusalReason Reason, int? AppVersion);

/// <summary>
/// Whether the window reached the background app (docs/app-ui.md "The Link to the Background App"), and the sentence the window shows
/// for it.
/// </summary>
internal union LinkState(Reaching, Connected, NotRunning, TurnedAway)
{
    /// <summary>
    /// Whether the window can't reach the background app, so that the link's banner shows: no app answered, or it
    /// turned the window away. Not while the first try runs, nor once connected.
    /// </summary>
    public bool IsDown => this is NotRunning or TurnedAway;

    /// <summary>The sentence the window shows.</summary>
    public string Text => this switch
    {
        Reaching => "Reaching the background app…",
        Connected => "Connected to the background app.",
        NotRunning => "The background app is not running. Start Mags, and this window connects to it.",
        TurnedAway { Reason: var reason, AppVersion: var version } => $"This window can't work with the background app: {Words(reason, version)}.",
    };

    /// <summary>
    /// The UI's own words for a refusal's reason, since none crosses the pipe. They say no more than the reason does,
    /// since the app sends most and the window finds some itself in what the app sent.
    /// </summary>
    private static string Words(RefusalReason reason, int? appVersion) => reason switch
    {
        RefusalReason.VersionDiffers when appVersion is { } version =>
            $"it speaks protocol {version}, and this window {Contract.ProtocolVersion}",
        RefusalReason.VersionDiffers => $"it speaks another protocol than this window's {Contract.ProtocolVersion}",
        RefusalReason.NoHelloInTime => "it had no hello from this window in time",
        RefusalReason.FirstMessageNotHello => "a first message was no hello",
        RefusalReason.LengthOutsideBound => "a message's length was outside the bound",
        RefusalReason.NotAMessage => "a message was not understood",
        RefusalReason.AnotherAccountsPipe => "its pipe belongs to another account",
        _ => $"a reason this window does not know ({reason})",
    };
}
