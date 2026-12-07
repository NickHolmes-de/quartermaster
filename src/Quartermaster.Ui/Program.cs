using System.Diagnostics;
using Avalonia;

namespace Quartermaster.Ui;

/// <summary>
/// The UI executable's entry point (ADR 0043, docs/app.md "The UI Executable"): one instance in the session, whose
/// window a second start brings forward.
/// </summary>
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        App? app = null;
        using var instance = UiInstance.TryAcquire(() => app?.BringForward());
        if (instance is null)
        {
            return 0;
        }

        // A window the player is using runs at normal priority, not at the below-normal one it inherits from the
        // background app, which keeps out of the game's way.
        using (var self = Process.GetCurrentProcess())
        {
            self.PriorityClass = ProcessPriorityClass.Normal;
        }

        // The guard is given up as the window's app exits, so that a start that comes while this process ends opens a
        // window of its own rather than asking this one.
        return AppBuilder.Configure(() => app = new App { Exiting = instance.Dispose })
            .UseWin32()
            .UseSkia()
            .UseHarfBuzz()
            .StartWithClassicDesktopLifetime(args);
    }
}
