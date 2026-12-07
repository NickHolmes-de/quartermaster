namespace Mags.Protocol;

/// <summary>
/// The names the background app and the UI executable share, so that each is written once: the pipe's
/// (docs/app-pipe.md "The Pipe"), the UI's single instance and its overlay argument (docs/app.md "The UI Executable").
/// </summary>
public static class Contract
{
    /// <summary>
    /// The pipe's name, which the background app serves and the UI opens: the same in every Windows session (ADR 0048),
    /// since <c>CurrentUserOnly</c> and <c>FirstPipeInstance</c>, not the name, protect the pipe.
    /// </summary>
    public const string PipeName = "Mags.BackgroundApp";

    /// <summary>
    /// The named mutex the running UI holds until it exits, which the background app waits on before it applies an
    /// update; <c>Local\</c> is the player's own session.
    /// </summary>
    public const string UiMutexName = @"Local\MagsUI";

    /// <summary>
    /// The UI executable's argument that starts it for the overlay alone, with no window: it shows the overlay if the
    /// background app says so as it connects, and ends if not.
    /// </summary>
    public const string OverlayArgument = "--overlay";
}
