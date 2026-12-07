using Mags;
using Mags.App;

// A command moves what was kept under the app's old name before it runs, as the background app does after its guard
// (docs/app-files.md "Where Its Files Live"), so that whichever starts first moves it. While a build from before the
// rename runs, it refuses, since that build holds the old folder and the command could start the new one beside it.
if (args.Length > 0 && OperatingSystem.IsWindows())
{
    if (OldName.BuildRunning())
    {
        await Console.Error.WriteLineAsync("A build of the app from before its rename is running: quit it from its tray icon first.");
        return 1;
    }

    foreach (var move in OldName.MoveAll())
    {
        await Console.Error.WriteLineAsync(move.Text);
    }
}

// The commands are in AppCommands: telemetry-schema and telemetry-watch for the developer
// (docs/telemetry-recording.md "Watching the Stream"), and with no command, the background app.
return await AppCommands.InvokeAsync(args);
