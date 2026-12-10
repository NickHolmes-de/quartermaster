using System.ComponentModel;
using System.Globalization;
using Mags.Protocol;

namespace MagsUI.Overlay;

/// <summary>
/// What the earnings panel shows (docs/overlay.md "Earnings"): up to three lines, each only when the background app's
/// last <see cref="AppMessage.EarningsReading"/> has its figure: this session's aUEC per hour, the open run's costs so
/// far, and the last run's result. A figure below 0 is a positive figure with its word, "down" or "loss" (docs/crew-member-query.md "The Views"), so
/// that a sign is never missed. It changes only as a reading comes, so that the panel draws nothing at rest.
/// </summary>
internal sealed class EarningsPanelModel : INotifyPropertyChanged
{
    private IReadOnlyList<string> _lines = [];

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised as the panel turns to have a figure or to have none, so that its window shows or hides.</summary>
    public event Action? ShowingChanged;

    /// <summary>The panel's lines, in order: the rate, the open run, the last run, each only when it has a figure.</summary>
    public IReadOnlyList<string> Lines
    {
        get => _lines;
        private set
        {
            _lines = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Lines)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Empty)));
        }
    }

    /// <summary>Whether there is no figure, so that the interactive mode says so.</summary>
    public bool Empty => _lines.Count == 0;

    /// <summary>Whether there is a figure, the one time the panel shows in the always-on mode.</summary>
    public bool Showing => !Empty;

    /// <summary>Shows the reading the app sent; null as the link goes.</summary>
    public void Show(AppMessage.EarningsReading? reading)
    {
        var lines = LinesOf(reading);
        if (lines.SequenceEqual(_lines))
        {
            return;
        }

        var was = Showing;
        Lines = lines;
        if (was != Showing)
        {
            ShowingChanged?.Invoke();
        }
    }

    /// <summary>The lines for <paramref name="reading"/>.</summary>
    public static List<string> LinesOf(AppMessage.EarningsReading? reading)
    {
        var lines = new List<string>(3);
        if (reading?.RatePerHour is { } rate)
        {
            lines.Add(rate < 0 ? $"This session: {Aeuc(-rate)} an hour down" : $"This session: {Aeuc(rate)} an hour");
        }

        if (reading?.Open is { } open)
        {
            lines.Add($"{Doing(open.Activity)}: {Aeuc(open.Spent)} spent, {Age(open.Minutes)}");
        }

        if (reading?.Last is { } last)
        {
            var result = last.Profit < 0 ? $"{Aeuc(-last.Profit)} loss" : $"{Aeuc(last.Profit)} profit";
            lines.Add($"Last run, {Name(last.Activity)}: {result}");
        }

        return lines;
    }

    private static string Aeuc(long amount) => string.Create(CultureInfo.InvariantCulture, $"{amount:N0} aUEC");

    private static string Age(int minutes) => minutes < 60
        ? string.Create(CultureInfo.InvariantCulture, $"{minutes} min")
        : string.Create(CultureInfo.InvariantCulture, $"{minutes / 60} h {minutes % 60} min");

    /// <summary>An open run's activity as what the player is doing.</summary>
    private static string Doing(ActivityName activity) => activity switch
    {
        ActivityName.Trade => "Trading",
        ActivityName.Mining => "Mining",
        ActivityName.Salvage => "Salvage",
        _ => "Contract",
    };

    private static string Name(ActivityName activity) => activity switch
    {
        ActivityName.Trade => "trade",
        ActivityName.Mining => "mining",
        ActivityName.Salvage => "salvage",
        _ => "contract",
    };
}
