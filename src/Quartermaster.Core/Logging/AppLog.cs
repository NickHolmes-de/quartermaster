using System.Buffers;
using System.Globalization;
using System.Text;

namespace Quartermaster.Logging;

/// <summary>
/// The app's log: one file, written from any thread, so that an error is caught even before the
/// rest of the app is up. It holds what happened and no values.
/// </summary>
public sealed class AppLog : IDisposable
{
    /// <summary>The log's file name; the previous run's is <c>quartermaster.1.log</c>.</summary>
    public const string FileName = "quartermaster.log";

    private const string PreviousFileName = "quartermaster.1.log";
    private const string ProfileMarker = "%USERPROFILE%";
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    /// <summary>The characters of a time as <see cref="TimeFormat"/> writes it.</summary>
    private const int TimeLength = 24;

    /// <summary>The longest line put together in the stack.</summary>
    private const int LongestStackLine = 512;

    private readonly TextWriter _writer;
    private readonly TimeProvider _time;
    private readonly string? _profile;
    private readonly Lock _lock = new();

    /// <summary>Set under the lock by <see cref="Dispose"/>, after which a line is dropped.</summary>
    private bool _closed;

    /// <param name="profile">The player's profile folder, written as <c>%USERPROFILE%</c>; null or empty for none.</param>
    public AppLog(TextWriter writer, TimeProvider time, string? profile)
    {
        _writer = writer;
        _time = time;
        _profile = string.IsNullOrEmpty(profile) ? null : profile;
    }

    /// <summary>
    /// Whether debug lines are written, as the settings say. It is read and written with volatile semantics, so that a
    /// change on one thread is seen on the others.
    /// </summary>
    public bool DebugEnabled
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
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

    /// <summary>Writes an error, with the exception as <see cref="Describe"/> gives it (DATA-6).</summary>
    public void Error(string message, Exception? exception = null) =>
        Write("ERROR", exception is null ? message : $"{message}: {Describe(exception)}");

    /// <summary>
    /// An exception as the log may hold it (DATA-6): its type and the method that raised it, and the same for the
    /// exception within it, never its message, its data or a stack trace's file paths, since those may carry input
    /// from the game. The method is read from the stack trace's first line, up to its parameters.
    /// </summary>
    public static string Describe(Exception exception)
    {
        var text = new StringBuilder(exception.GetType().Name);
        if (Thrower(exception) is { } method)
        {
            text.Append(" in ").Append(method);
        }

        if (exception.InnerException is { } inner)
        {
            text.Append(" (from ").Append(Describe(inner)).Append(')');
        }

        return text.ToString();
    }

    private static string? Thrower(Exception exception)
    {
        var trace = exception.StackTrace;
        if (string.IsNullOrEmpty(trace))
        {
            return null;
        }

        var first = trace.AsSpan().TrimStart();
        var end = first.IndexOfAny('\r', '\n');
        if (end >= 0)
        {
            first = first[..end];
        }

        if (first.StartsWith("at ", StringComparison.Ordinal))
        {
            first = first[3..];
        }

        var parameters = first.IndexOf('(');
        if (parameters >= 0)
        {
            first = first[..parameters];
        }

        // A method's name holds letters, digits and the punctuation of generic and nested types, never a space.
        var name = first.Trim().ToString();
        return name.Length == 0 || name.Contains(' ', StringComparison.Ordinal) ? null : name;
    }

    public void Warning(string message) => Write("WARN", message);

    public void Info(string message) => Write("INFO", message);

    public void Debug(string message)
    {
        if (DebugEnabled)
        {
            Write("DEBUG", message);
        }
    }

    /// <summary>
    /// Closes the log. A line written after it is dropped, so that a thread that logs late, such as the telemetry
    /// connection's while the app shuts down, never throws.
    /// </summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
            try
            {
                _writer.Dispose();
            }
            catch (IOException)
            {
                // The last flush failed, as on a full disk; the lines it held are lost, and the log is closed all the same.
            }
        }
    }

    private void Write(string level, string message)
    {
        if (_profile is not null)
        {
            message = message.Replace(_profile, ProfileMarker, StringComparison.OrdinalIgnoreCase);
        }

        // The line is put together in the stack, or a rented buffer for a long one, and written in one call, since the
        // writer flushes at each.
        var length = TimeLength + 1 + level.Length + 1 + message.Length;
        char[]? rented = null;
        Span<char> line = length <= LongestStackLine ? stackalloc char[LongestStackLine] : (rented = ArrayPool<char>.Shared.Rent(length));
        try
        {
            _time.GetUtcNow().TryFormat(line, out var written, TimeFormat, CultureInfo.InvariantCulture);
            line[written++] = ' ';
            level.CopyTo(line[written..]);
            written += level.Length;
            line[written++] = ' ';
            message.CopyTo(line[written..]);
            written += message.Length;
            WriteLine(line[..written]);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    private void WriteLine(ReadOnlySpan<char> line)
    {
        lock (_lock)
        {
            if (_closed)
            {
                return;
            }

            // A line that can't be written, as on a full disk, is dropped, so that a thread that logs, often inside its
            // own catch, never throws.
            try
            {
                _writer.WriteLine(line);
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException)
            {
            }
        }
    }
}
