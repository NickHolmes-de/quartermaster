using System.Text;
using Quartermaster.App.Native;

namespace Quartermaster.Reports;

/// <summary>The console a player's command talks to.</summary>
internal static class ConsoleWindow
{
    /// <summary>
    /// Opens a console window when the process has none, as when the manifest's detached policy gave it none or the
    /// tray started it, and points the standard streams at it. Nothing has been written to the console before.
    /// </summary>
    public static void Ensure()
    {
        if (!OperatingSystem.IsWindows() || NativeMethods.GetConsoleWindow() != 0 || !NativeMethods.AllocConsole())
        {
            return;
        }

        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true });
        Console.SetError(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });
        Console.SetIn(new StreamReader(Console.OpenStandardInput(), utf8));
    }
}
