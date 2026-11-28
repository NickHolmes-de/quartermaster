using Quartermaster.Ledger;
using Quartermaster.Logging;

namespace Quartermaster.Tests.Ledger;

public sealed class LedgerWriterTests : IDisposable
{
    private readonly StringWriter _logText = new();

    public void Dispose() => _logText.Dispose();

    [Fact]
    public async Task WriteAsync_AnUnexpectedException_KeepsTheRecordsAndShowsTheProblem()
    {
        // A null character makes the path invalid, which throws an ArgumentException, not an IOException.
        var writer = new LedgerWriter("ledger\0.jsonl", (_, _) => Task.CompletedTask, new AppLog(_logText, TimeProvider.System, profile: null));
        var changed = 0;
        writer.FailingChanged += () => changed++;
        writer.Add(new LedgerRecord { Kind = LedgerKinds.GameStart, Time = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero) });

        await writer.WriteAsync(TestContext.Current.CancellationToken);

        Assert.True(writer.IsFailing);
        Assert.Equal(1, changed);
        Assert.Equal(1, writer.Unwritten);
        Assert.Contains("The ledger can't be written, so 1 records wait: ArgumentException", _logText.ToString(), StringComparison.Ordinal);
    }
}
