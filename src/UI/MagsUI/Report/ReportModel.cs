using System.ComponentModel;
using System.Globalization;
using Mags.Protocol;
using Mags.Protocol.Text;

namespace MagsUI.Report;

/// <summary>
/// What the report window shows (docs/overlay.md "The Report Window"): the period picked, all time or one month, and a
/// page for each of the report's pages, as the background app sent them for that period. Picking a period asks for it
/// (<see cref="PeriodAsked"/>), and each page waits until its own answer comes, so that a page never shows one period's
/// figures under another's name. Every text in it is cleaned (GAME-22), since factions, stops and ships come from the game.
/// </summary>
internal sealed class ReportModel : INotifyPropertyChanged
{
    /// <summary>What a page says while its figures are on their way.</summary>
    public const string Waiting = "Working the report out…";

    /// <summary>What a page says while the window can't reach the background app.</summary>
    public const string NotConnected = "The report shows once Mags is running.";

    private static readonly PeriodChoice s_allTime = new(ReportPeriod.AllTime, "All time");

    private IReadOnlyList<string> _months = [];
    private IReadOnlyList<PeriodChoice> _periods = [s_allTime];
    private PeriodChoice? _selected = s_allTime;
    private string _period = ReportPeriod.AllTime;
    private ReportPageModel _current;
    private bool _connected;

    public ReportModel()
    {
        Pages =
        [
            new ReportPageModel(ReportPageName.Earnings, "Earnings"),
            new ReportPageModel(ReportPageName.RunningCosts, "Running costs"),
            new ReportPageModel(ReportPageName.Losses, "Losses"),
            new ReportPageModel(ReportPageName.Fuel, "Fuel between stops"),
        ];
        _current = Pages[0];
        Forget();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised with the period to ask the app for, as the window opens or the player picks another.</summary>
    public event Action<string>? PeriodAsked;

    /// <summary>The report's pages, in the order the window lists them.</summary>
    public IReadOnlyList<ReportPageModel> Pages { get; }

    /// <summary>The page shown.</summary>
    public ReportPageModel Current
    {
        get => _current;
        set
        {
            // A list box that loses its selection sets null, which keeps the page shown.
            if (value is null || ReferenceEquals(value, _current))
            {
                return;
            }

            _current = value;
            Changed(nameof(Current));
        }
    }

    /// <summary>The periods offered: all time, then each month with a figure, newest first.</summary>
    public IReadOnlyList<PeriodChoice> Periods
    {
        get => _periods;
        private set
        {
            _periods = value;
            Changed(nameof(Periods));
        }
    }

    /// <summary>The period picked; picking another asks the app for it.</summary>
    public PeriodChoice? Selected
    {
        get => _selected;
        set
        {
            // A combo box whose items change may set null, which keeps the period asked for.
            if (value is null || value == _selected)
            {
                return;
            }

            _selected = value;
            Changed(nameof(Selected));
            if (value.Period != _period)
            {
                Ask(value.Period);
            }
        }
    }

    /// <summary>
    /// The window opened while the link is up, or the link came back while it is open: the period picked is asked for
    /// again.
    /// </summary>
    public void Opened()
    {
        _connected = true;
        Ask(_period);
    }

    /// <summary>
    /// The link went, or an ask could not be sent: each page says so, and a period picked meanwhile is only kept, until
    /// <see cref="Opened"/> asks for it.
    /// </summary>
    public void Forget()
    {
        _connected = false;
        foreach (var page in Pages)
        {
            page.Wait(NotConnected);
        }
    }

    /// <summary>
    /// Takes a message of the report's: the months offered, or a page, which is shown only when it is of the period
    /// asked for, so that a late answer for a period left behind is dropped.
    /// </summary>
    public void Show(AppMessage message)
    {
        switch (message)
        {
            case AppMessage.ReportPeriods { Months: var months }:
                ShowMonths(months);
                break;
            case AppMessage.ReportPage page when page.Period == _period:
                Pages.FirstOrDefault(shown => shown.Name == page.Page)?.Show(page);
                break;
            default:
                break;
        }
    }

    /// <summary>A month's name as the window shows it, as "November 2026"; one not well formed is shown cleaned, as it came.</summary>
    public static string MonthText(string month) =>
        DateOnly.TryParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date.ToString("MMMM yyyy", CultureInfo.InvariantCulture)
            : UnsafeCharacters.Replace(month);

    private void ShowMonths(IReadOnlyList<string> months)
    {
        if (months.SequenceEqual(_months, StringComparer.Ordinal))
        {
            return;
        }

        _months = months;
        Periods = [s_allTime, .. months.Where(ReportPeriod.IsWellFormed).Select(month => new PeriodChoice(month, MonthText(month)))];

        // The month asked for is kept picked; one that no longer has a figure gives way to all time.
        if (Periods.FirstOrDefault(choice => choice.Period == _period) is { } kept)
        {
            _selected = kept;
            Changed(nameof(Selected));
        }
        else
        {
            _selected = s_allTime;
            Changed(nameof(Selected));
            Ask(ReportPeriod.AllTime);
        }
    }

    private void Ask(string period)
    {
        _period = period;
        if (!_connected)
        {
            return;
        }

        foreach (var page in Pages)
        {
            page.Wait(Waiting);
        }

        PeriodAsked?.Invoke(period);
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}

/// <summary>A period the window offers: its value on the pipe, and its text, as "All time" or "November 2026".</summary>
internal sealed record PeriodChoice(string Period, string Text);
