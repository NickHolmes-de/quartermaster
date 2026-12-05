using System.CommandLine;

namespace Quartermaster.Recordings;

/// <summary>
/// <c>Quartermaster.exe summarise-session [--telemetry file] [--log file] [--output file]</c>: sums up a
/// recorded session as a timeline without personal data (docs/telemetry-recording.md "Summarising a Session"). It reads
/// only the files named, and writes only to the file named by <c>--output</c>, which must be new, or else to
/// the console.
/// </summary>
internal static class SummariseCommand
{
    public const string Name = "summarise-session";

    public static Command Create()
    {
        var telemetry = new Option<string?>("--telemetry") { Description = "A capture written by telemetry-watch --record.", HelpName = "file" };
        var log = new Option<string?>("--log") { Description = "The session's Game.log.", HelpName = "file" };
        var output = new Option<string?>("--output") { Description = "Write the summary to this new file; the console when left out.", HelpName = "file" };
        var command = new Command(Name, "Sum up a recorded session, a telemetry capture and its Game.log, as a timeline without personal data.")
        {
            telemetry,
            log,
            output,
        };
        command.SetAction((parse, _) => Task.FromResult(Run(parse.GetValue(telemetry), parse.GetValue(log), parse.GetValue(output))));
        return command;
    }

    /// <summary>
    /// Exits 0 when the summary was written, 1 when a file can't be read or holds nothing to summarise, and
    /// 2 when no file is named or the output exists.
    /// </summary>
    internal static int Run(string? telemetryPath, string? logPath, string? outputPath, TextWriter? console = null)
    {
        console ??= Console.Out;
        if (telemetryPath is null && logPath is null)
        {
            Console.Error.WriteLine("Name a capture with --telemetry, a Game.log with --log, or both.");
            return AppCommands.WrongArguments;
        }

        if (outputPath is not null && File.Exists(outputPath))
        {
            Console.Error.WriteLine("The output file exists, and is not overwritten. Name a new file.");
            return AppCommands.WrongArguments;
        }

        string summary;
        try
        {
            var capture = telemetryPath is null ? null : CaptureContentFromFile(telemetryPath);
            summary = SessionSummary.BuildFromReader(capture, logPath is null ? null : feed => ReadLog(logPath, feed));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine($"Cannot summarise: {e.Message}");
            return 1;
        }

        if (outputPath is null)
        {
            console.Write(summary);
            return 0;
        }

        try
        {
            using var stream = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false));
            writer.Write(summary);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine($"Cannot write the summary: {e.Message}");
            return 1;
        }

        return 0;
    }

    /// <summary>
    /// Hands on each line of the log at <paramref name="path"/> as a span, read as the app reads <c>Game.log</c>
    /// (<see cref="Game.GameLog.GameLogReader"/>), the last line too though it has no line end.
    /// </summary>
    /// <exception cref="FileNotFoundException">There is no such log.</exception>
    private static void ReadLog(string path, Game.GameLog.GameLogReader.LineHandler feed)
    {
        // The reader takes a missing file as one not written yet; here it is a name given wrongly.
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Could not find file '{Path.GetFileName(path)}'.");
        }

        var reader = new Game.GameLog.GameLogReader();
        reader.Read(path, feed);
        reader.Flush(feed);
    }

    private static Game.Telemetry.CaptureContent CaptureContentFromFile(string path) =>
        Game.Telemetry.CaptureContent.Read(File.ReadLines(path));
}
