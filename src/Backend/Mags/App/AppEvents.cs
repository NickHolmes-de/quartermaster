using Mags.Logging;

namespace Mags.App;

/// <summary>
/// The background app's named event beside its mutex (docs/app.md "The Process", LOCAL-12): Show, which a second start
/// with no arguments sets, opens the settings window, as the tray's "Settings…" does. It is made as soon as the mutex is
/// held, so that a start in the moments the app takes to start finds it, and listened to once the app runs: an
/// auto-reset event set meanwhile stays set until then.
/// </summary>
internal sealed class AppEvents : IDisposable
{
    /// <summary>The event that opens the settings window; <c>Local\</c> is the player's own session.</summary>
    public const string ShowName = @"Local\Mags.Show";

    private readonly EventWaitHandle? _show;
    private RegisteredWaitHandle? _wait;
    private bool _disposed;

    private AppEvents(EventWaitHandle? show) => _show = show;

    /// <summary>
    /// Makes the event. One whose name another process took first, as an event, as another kind of object or with access
    /// the player lacks, is left out, so that the app runs without it.
    /// </summary>
    public static AppEvents Create(string showName = ShowName) => new(Make(showName));

    /// <summary>
    /// Waits on the event, when it was made, calling the command on a pool thread each time it is set, and logs, by its
    /// name alone, that it was left out otherwise. Called once.
    /// </summary>
    /// <param name="show">The tray's "Settings…" (<see cref="IAppCommands.OpenSettings"/>).</param>
    public void Listen(Action show, AppLog log)
    {
        if (_show is null)
        {
            log.Warning("The named event Show was made by another process first, so the app runs without it");
            return;
        }

        _wait = ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => show(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <summary>
    /// A start that found the app running and was given no arguments, the only start that asks it to show (AppCommands):
    /// sets Show, so that the shortcut always does something the player can see. False when there is no Show it can set.
    /// </summary>
    public static bool AskToShow(string showName = ShowName)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            if (!EventWaitHandle.TryOpenExisting(showName, out var handle))
            {
                return false;
            }

            using (handle)
            {
                // The running app may take the foreground for the window it opens: the start that asks was given it by the
                // click.
                Native.NativeMethods.AllowSetForegroundWindow(Native.NativeMethods.ASFW_ANY);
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

    /// <summary>Stops waiting and gives the event up; a second call does nothing.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _wait?.Unregister(null);
        _show?.Dispose();
    }
}
