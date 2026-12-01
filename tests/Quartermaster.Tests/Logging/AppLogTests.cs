using Quartermaster.Logging;

namespace Quartermaster.Tests.Logging;

public sealed class AppLogTests : IDisposable
{
    private readonly StringWriter _text = new();

    public void Dispose() => _text.Dispose();

    [Fact]
    public void Info_APathUnderTheProfile_IsWrittenFromUserProfile()
    {
        var log = new AppLog(_text, TimeProvider.System, @"C:\Users\Player");

        log.Info(@"Read c:\users\player\AppData\x.log");

        Assert.EndsWith(@"INFO Read %USERPROFILE%\AppData\x.log" + Environment.NewLine, _text.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Info_AfterDispose_IsANoOp()
    {
        var log = new AppLog(_text, TimeProvider.System, profile: null);
        log.Info("before");
        log.Dispose();

        // A thread that logs late, as the telemetry connection may while the app shuts down, must not throw.
        log.Info("after");
        log.Error("after", new InvalidOperationException());
    }

    [Fact]
    public void Info_ALineThatCantBeWritten_IsDroppedAndTheNextIsWritten()
    {
        using var writer = new FailingWriter();
        var log = new AppLog(writer, TimeProvider.System, profile: null);

        // A full disk, as the ledger's warning would meet, must not throw into the caller's catch.
        writer.Failure = new IOException("There is not enough space on the disk.");
        log.Warning("dropped");
        writer.Failure = new ObjectDisposedException("writer");
        log.Error("dropped too", new InvalidOperationException());
        writer.Failure = null;
        log.Info("written");

        Assert.EndsWith("INFO written" + Environment.NewLine, writer.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("dropped", writer.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A writer whose next line fails with <see cref="Failure"/> while one is set.</summary>
    private sealed class FailingWriter : StringWriter
    {
        public Exception? Failure { get; set; }

        public override void WriteLine(string? value)
        {
            if (Failure is { } failure)
            {
                throw failure;
            }

            base.WriteLine(value);
        }

        public override void WriteLine(ReadOnlySpan<char> buffer)
        {
            if (Failure is { } failure)
            {
                throw failure;
            }

            base.WriteLine(buffer);
        }
    }

    private static void ThrowWithMarker() =>
        throw new InvalidDataException("A message with MARKER-VALUE in it") { Data = { ["key"] = "MARKER-DATA" } };

    private static Exception Caught(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException)
        {
            return e;
        }

        throw new InvalidOperationException("Nothing was thrown.");
    }

    [Fact]
    public void Error_AnExceptionWithInput_IsWrittenByItsTypeAndMethodOnly()
    {
        var log = new AppLog(_text, TimeProvider.System, profile: null);

        log.Error("The stream failed", Caught(ThrowWithMarker));

        var written = _text.ToString();
        Assert.DoesNotContain("MARKER", written, StringComparison.Ordinal);
        Assert.DoesNotContain(".cs", written, StringComparison.Ordinal);
        Assert.Contains("ERROR The stream failed: InvalidDataException in ", written, StringComparison.Ordinal);
        Assert.Contains(nameof(ThrowWithMarker), written, StringComparison.Ordinal);
    }

    [Fact]
    public void Describe_AnInnerException_NamesItsTypeToo()
    {
        var outer = Caught(() =>
        {
            try
            {
                ThrowWithMarker();
            }
            catch (InvalidDataException e)
            {
                throw new InvalidOperationException("MARKER-OUTER", e);
            }
        });

        var text = AppLog.Describe(outer);

        Assert.StartsWith("InvalidOperationException in ", text, StringComparison.Ordinal);
        Assert.Contains("(from InvalidDataException in ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Describe_AnExceptionNeverThrown_IsItsTypeAlone() =>
        Assert.Equal("IOException", AppLog.Describe(new IOException("MARKER-PATH")));

    [Fact]
    public void Debug_OnlyWhenEnabled_IsWritten()
    {
        var log = new AppLog(_text, TimeProvider.System, profile: null);

        log.Debug("hidden");
        log.DebugEnabled = true;
        log.Debug("shown");

        Assert.DoesNotContain("hidden", _text.ToString(), StringComparison.Ordinal);
        Assert.Contains("DEBUG shown", _text.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Open_ASecondRun_KeepsThePreviousLog()
    {
        var folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            using (var first = AppLog.Open(folder))
            {
                first.Info("first run");
            }

            using (var second = AppLog.Open(folder))
            {
                second.Info("second run");
            }

            Assert.Contains("first run", File.ReadAllText(Path.Combine(folder, "quartermaster.1.log")), StringComparison.Ordinal);
            Assert.DoesNotContain("first run", File.ReadAllText(Path.Combine(folder, AppLog.FileName)), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
