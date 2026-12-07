using Mags.Logging;

namespace Mags.App;

/// <summary>
/// The background app's two named events beside its mutex (docs/app.md "The Process", LOCAL-12): Show, which a second
/// start with no arguments sets, opens the settings window, and Quit, which the uninstall hook sets, shuts the app down,
/// each as its click in the tray does. They are made as soon as the mutex is held, so that a start or a hook in the
/// moments the app takes to start finds them, and listened to once the app runs: an auto-reset event set meanwhile stays
/// set until then.
/// </summary>
internal sealed class AppEvents : IDisposable
{
    /// <summary>The event that opens the settings window; <c>Local\</c> is the player's own session.</summary>
    public const string ShowName = @"Local\Mags.Show";

    /// <summary>The event that shuts the app down.</summary>
    public const string QuitName = @"Local\Mags.Quit";

    private readonly EventWaitHandle? _show;
    private readonly EventWaitHandle? _quit;
    private readonly List<RegisteredWaitHandle> _waits = [];
    private bool _disposed;

    private AppEvents(EventWaitHandle? show, EventWaitHandle? quit)
    {
        _show = show;
        _quit = quit;
    }

    /// <summary>
    /// Makes both events. One whose name another process took first, as an event, as another kind of object or with
    /// access the player lacks, is left out, so that the app runs without it.
    /// </summary>
    public static AppEvents Create(string showName = ShowName, string quitName = QuitName) =>
        new(Make(showName), Make(quitName));

    /// <summary>
    /// Waits on each event made, calling its command on a pool thread each time it is set, and logs, by its name alone, each
    /// that was left out. Called once.
    /// </summary>
    /// <param name="show">The tray's "Settings…" (<see cref="IAppCommands.OpenSettings"/>).</param>
    /// <param name="quit">The tray's "Quit" (<see cref="IAppCommands.Quit"/>).</param>
    public void Listen(Action show, Action quit, AppLog log)
    {
        Listen(_show, "Show", show, log);
        Listen(_quit, "Quit", quit, log);
    }

    /// <summary>
    /// A start that found the app running and was given no arguments, the only start that asks it to show (AppCommands):
    /// sets Show, so that the shortcut always does something the player can see. False when there is no Show it can set.
    /// </summary>
    public static bool AskToShow(string showName = ShowName) => Ask(showName, giveForeground: true);

    /// <summary>
    /// The uninstall hook asking the running app to quit, as the tray's "Quit" does: sets Quit. False when there is no Quit
    /// it can set.
    /// </summary>
    public static bool AskToQuit(string quitName = QuitName) => Ask(quitName, giveForeground: false);

    private static bool Ask(string name, bool giveForeground)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            if (!EventWaitHandle.TryOpenExisting(name, out var handle))
            {
                return false;
            }

            using (handle)
            {
                // For Show, the running app may take the foreground for the window it opens: the start that asks was given
                // it by the click. The uninstall hook's Quit opens nothing, so it gives nothing.
                if (giveForeground)
                {
                    Native.NativeMethods.AllowSetForegroundWindow(Native.NativeMethods.ASFW_ANY);
                }

                return handle.Set();
            }
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
        {
            return false;
        }
    }

    private static EventWaitHandle? Make(string name)
    {
        try
        {
            var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name, out var created);
            if (created)
            {
                return handle;
            }

            handle.Dispose();
            return null;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
        {
            return null;
        }
    }

    private void Listen(EventWaitHandle? handle, string label, Action command, AppLog log)
    {
        if (handle is null)
        {
            log.Warning($"The named event {label} was made by another process first, so the app runs without it");
            return;
        }

        _waits.Add(ThreadPool.RegisterWaitForSingleObject(handle, (_, _) => command(), null, Timeout.Infinite, executeOnlyOnce: false));
    }

    /// <summary>Stops waiting and gives both events up; a second call does nothing.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var wait in _waits)
        {
            wait.Unregister(null);
        }

        _show?.Dispose();
        _quit?.Dispose();
    }
}
