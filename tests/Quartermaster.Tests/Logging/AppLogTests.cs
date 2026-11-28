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
