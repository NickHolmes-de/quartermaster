namespace Mags.Protocol;

/// <summary>The UI executable's command-line arguments, which the background app starts it with (docs/app.md "The UI Executable").</summary>
public static class UiArguments
{
    /// <summary>
    /// Starts the UI for the overlay alone, with no window: it shows the overlay if the background app says so as it
    /// connects, and ends if not.
    /// </summary>
    public const string Overlay = "--overlay";
}
