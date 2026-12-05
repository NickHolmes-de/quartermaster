using System.Globalization;

namespace Quartermaster.Game.Telemetry;

/// <summary>Writes a capture, one line per change, flushed at once so that a crash loses nothing written.</summary>
public sealed class CaptureWriter : IDisposable
{
    private readonly StreamWriter _writer;

    /// <summary>Starts a capture in a new file. Throws <see cref="IOException"/> when the file exists, so that no file of the player's is overwritten.</summary>
    public CaptureWriter(string path, DateTimeOffset started)
    {
        _writer = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new System.Text.UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
        _writer.WriteLine(Capture.Header);
        _writer.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{Capture.StartedPrefix}{started.ToUniversalTime():yyyy-MM-ddTHH:mm:ss.fffZ}"));
    }

    /// <summary>Writes a change when the capture keeps its path.</summary>
    public void Write(TimeSpan elapsed, string path, FieldKind kind, string? value)
    {
        if (Capture.Keeps(path, kind))
        {
            _writer.WriteLine(Capture.Line(elapsed, path, value));
        }
    }

    public void Dispose() => _writer.Dispose();
}
