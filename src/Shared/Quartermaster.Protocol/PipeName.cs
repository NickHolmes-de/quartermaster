using System.Diagnostics;

namespace Quartermaster.Protocol;

/// <summary>The pipe's name, which the background app serves and the UI opens (docs/app-pipe.md "The Pipe").</summary>
public static class PipeName
{
    /// <summary>
    /// The pipe's name in the player's Windows session, so that the players of two sessions on one PC each reach their
    /// own app.
    /// </summary>
    public static string ForThisSession()
    {
        using var process = Process.GetCurrentProcess();
        return $"Quartermaster.{process.SessionId}.BackgroundApp";
    }
}
