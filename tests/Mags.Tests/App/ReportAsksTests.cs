using Mags.App;
using Mags.Ledger;
using Mags.Logging;
using Mags.Protocol;

namespace Mags.Tests.App;

/// <summary>The report window's asks (docs/overlay.md "The Report Window").</summary>
public sealed class ReportAsksTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly List<AppMessage> _sent = [];
    private readonly List<Action> _posted = [];
    private readonly ReportAsks _asks;
    private int _loads;

    public ReportAsksTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _asks = new ReportAsks(
            _ =>
            {
                _loads++;
                return Task.FromResult<IReadOnlyList<LedgerRecord>>(
                [
                    new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0 },
                    new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
                ]);
            },
            () => null,
            TimeZoneInfo.Utc,
            new ManualTime(T0.AddHours(1)),
            _posted.Add,
            _sent.Add,
            _log);
    }

    public void Dispose()
    {
        _asks.Dispose();
        _log.Dispose();
        _logText.Dispose();
    }

    /// <summary>Waits for the working-out, then runs what it posted, as the app's loop would.</summary>
    private async Task WorkedAsync()
    {
        await _asks.Working;
        foreach (var posted in _posted.ToArray())
        {
            posted();
        }

        _posted.Clear();
    }

    [Fact]
    public async Task Ask_AMonth_SendsTheMonthsThenEachPageOfIt()
    {
        _asks.Ask("2026-11");
        await WorkedAsync();

        Assert.IsType<AppMessage.ReportPeriods>(_sent[0]);
        Assert.Equal(
            [ReportPageName.Earnings, ReportPageName.RunningCosts, ReportPageName.Losses, ReportPageName.Fuel],
            _sent.Skip(1).Select(message => Assert.IsType<AppMessage.ReportPage>(message).Page));
        Assert.All(_sent.Skip(1), message => Assert.Equal("2026-11", ((AppMessage.ReportPage)message).Period));
    }

    [Fact]
    public async Task Ask_OnceStopped_ReadsNothing()
    {
        _asks.Stop();

        _asks.Ask(ReportPeriod.AllTime);
        await WorkedAsync();

        Assert.Equal(0, _loads);
        Assert.Empty(_sent);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026-13")]
    [InlineData("2026-1")]
    [InlineData("MARKER")]
    public async Task Ask_APeriodNotWellFormed_IsRefused_AndLoggedWithNoPartOfIt(string? period)
    {
        _asks.Ask(period);
        await WorkedAsync();

        Assert.Equal(0, _loads);
        Assert.Empty(_sent);
        Assert.Contains("A report was asked for a period that is not one", _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", _logText.ToString(), StringComparison.Ordinal);
    }
}
