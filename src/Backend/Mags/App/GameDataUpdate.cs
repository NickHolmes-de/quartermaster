using System.ComponentModel;
using System.Globalization;
using Mags.App.Actions;
using Mags.ConsoleCommands;
using Mags.Game;
using Mags.Logging;
using Mags.Protocol;

namespace Mags.App;

/// <summary>
/// The Game Data page's action (ADR 0047 "Each action", docs/locations.md "The Command"): the store of places updated by
/// <c>Mags.exe game-data update --game-folder &lt;folder&gt;</c> in a child process, so that the archive's code still
/// runs only in a short-lived process. The folder is the one <see cref="GameFolders.Find"/> gives, whose setting
/// <see cref="GameFolderCheck"/> passed (GAME-21); none found, or one that is not there, refuses it. It runs to its end
/// when the window goes, with no progress and no cancelling, since it takes seconds. Its outcome is the exit code alone;
/// the build it wrote is read from the file's header as the app reads a replaced file. Called on the dispatcher.
/// </summary>
/// <param name="folder">The game's folder, in <see cref="GameFolders.Find"/>'s order; null when none is found.</param>
/// <param name="send">Sends a message to the connected window, if one is.</param>
internal sealed class GameDataUpdate(ILauncher launcher, ActionRunner runner, Func<GameInstall?> folder, Action<AppMessage> send, AppLog log)
{
    /// <summary>
    /// The command's exit code when the folder holds no <c>Data.p4k</c>, or names no channel's folder, or the arguments
    /// are refused (<c>AppCommands.WrongArguments</c>, docs/locations.md "The Command").
    /// </summary>
    public const int NoArchiveExitCode = 2;

    /// <summary>The channel the last update started was for, so that the app reads that channel's file as it ends.</summary>
    public string? Channel { get; private set; }

    /// <summary>Starts the update in a child process with the game's folder found, or refuses it when none is.</summary>
    public void Start()
    {
        // A folder that is not there, as the default install folder with the game installed elsewhere, is refused here,
        // so that the page names the fix, rather than the child's failing on it.
        if (folder() is not { } install || !Directory.Exists(install.Folder))
        {
            log.Info($"The action {ActionKind.UpdateGameData} was refused, since no game folder is found");
            send(new AppMessage.ActionRefused(ActionKind.UpdateGameData, ActionRefusal.NoGameFolder));
            return;
        }

        string[] arguments = [GameDataCommand.Name, GameDataCommand.UpdateName, GameDataCommand.GameFolderName, install.Folder];
        if (runner.Start(new AppAction(
            ActionKind.UpdateGameData,
            WhenWindowGoes.RunOn,
            async (_, token) => Outcome(await RunAsync(arguments, token)))) is not null)
        {
            Channel = install.Channel;
        }
    }

    /// <summary>The child's exit code as the action's outcome.</summary>
    public static ActionOutcome Outcome(int? exitCode) => exitCode switch
    {
        0 => ActionOutcome.Done,
        NoArchiveExitCode => ActionOutcome.NoGameArchive,
        _ => ActionOutcome.Failed,
    };

    /// <summary>
    /// Runs the child to its end; its exit code, which the log says, or null when it could not be started, which the log
    /// says by Windows' error code alone. Nothing of its output, nor the folder, is logged.
    /// </summary>
    private async Task<int?> RunAsync(string[] arguments, CancellationToken token)
    {
        try
        {
            var exitCode = await launcher.RunAsync(arguments, token);
            log.Info(string.Create(CultureInfo.InvariantCulture, $"The game data's update exited with {exitCode}"));
            return exitCode;
        }
        catch (Win32Exception e)
        {
            log.Warning(string.Create(CultureInfo.InvariantCulture, $"The game data's update could not be started: error {e.NativeErrorCode}"));
            return null;
        }
        catch (InvalidOperationException e)
        {
            log.Warning($"The game data's update could not be started: {AppLog.Describe(e)}");
            return null;
        }
    }
}
