using System.Globalization;
using System.Text;

namespace Quartermaster.Logging;

/// <summary>
/// The app's log: one file, written from any thread, so that an error is caught even before the
/// rest of the app is up. It holds what happened and no values.
/// </summary>
internal sealed class AppLog : IDisposable
{
    /// <summary>The log's file name; the previous run's is <c>quartermaster.1.log</c>.</summary>
    public const string FileName = "quartermaster.log";

    private const string PreviousFileName = "quartermaster.1.log";
    private const string ProfileMarker = "%USERPROFILE%";

    private readonly TextWriter _writer;
    private readonly TimeProvider _time;
    private readonly string? _profile;
    private readonly Lock _lock = new();
    private volatile bool _debugEnabled;

    /// <param name="profile">The player's profile folder, written as <c>%USERPROFILE%</c>; null or empty for none.</param>
    public AppLog(TextWriter writer, TimeProvider time, string? profile)
    {
        _writer = writer;
        _time = time;
        _profile = string.IsNullOrEmpty(profile) ? null : profile;
    }

    /// <summary>
    /// Whether debug lines are written, as the settings say.
    /// </summary>
    public bool DebugEnabled
    {
        get => _debugEnabled;
        set => _debugEnabled = value;
    }

    /// <summary>
    /// Starts the log afresh in <paramref name="folder"/>, keeping the previous run's as <c>quartermaster.1.log</c>.
    /// </summary>
    public static AppLog Open(string folder)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, FileName);
        if (File.Exists(path))
        {
            File.Move(path, Path.Combine(folder, PreviousFileName), overwrite: true);
        }

        var writer = new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
        {
            AutoFlush = true,
        };
        return new AppLog(writer, TimeProvider.System, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    }

    public void Error(string message, Exception? exception = null) =>
        Write("ERROR", exception is null ? message : $"{message}: {exception}");

    public void Warning(string message) => Write("WARN", message);

    public void Info(string message) => Write("INFO", message);

    public void Debug(string message)
    {
        if (_debugEnabled)
        {
            Write("DEBUG", message);
        }
    }

    public void Dispose() => _writer.Dispose();

    private void Write(string level, string message)
    {
        if (_profile is not null)
        {
            message = message.Replace(_profile, ProfileMarker, StringComparison.OrdinalIgnoreCase);
        }

        var time = _time.GetUtcNow().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        lock (_lock)
        {
            _writer.WriteLine($"{time} {level} {message}");
        }
    }
}
