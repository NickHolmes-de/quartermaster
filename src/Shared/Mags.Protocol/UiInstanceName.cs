namespace Mags.Protocol;

/// <summary>
/// The name of the UI executable's single instance (docs/app.md "The UI Executable"), which the background app also
/// needs: it waits for the UI to end before it applies an update.
/// </summary>
public static class UiInstanceName
{
    /// <summary>The named mutex the running UI holds until it exits; <c>Local\</c> is the player's own session.</summary>
    public const string Mutex = @"Local\MagsUI";
}
