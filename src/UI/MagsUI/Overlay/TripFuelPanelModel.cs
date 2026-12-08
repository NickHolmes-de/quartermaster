using System.ComponentModel;
using System.Globalization;
using Mags.Protocol;

namespace MagsUI.Overlay;

/// <summary>One kind's line of the trip fuel panel, and its warning in the danger colour, or null where the fuel is enough.</summary>
internal sealed record TripFuelLine(string Text, string? Warning);

/// <summary>
/// What the trip fuel panel shows (docs/overlay.md "Trip Fuel"): for each kind of fuel, the share of the tank the next
/// leg usually takes and what is left after it and after the most, with "tight" or "not enough" where the callout would
/// speak, from the background app's last <see cref="AppMessage.TripFuelReading"/>. It changes only as a reading comes,
/// so that the panel draws nothing at rest.
/// </summary>
internal sealed class TripFuelPanelModel : INotifyPropertyChanged
{
    private IReadOnlyList<TripFuelLine> _lines = [];

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised as the panel turns to have a reading or to have none, so that its window shows or hides.</summary>
    public event Action? ShowingChanged;

    /// <summary>The panel's lines, one for each kind of fuel.</summary>
    public IReadOnlyList<TripFuelLine> Lines
    {
        get => _lines;
        private set
        {
            _lines = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Lines)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Empty)));
        }
    }

    /// <summary>Whether there is no reading, so that the interactive mode says so.</summary>
    public bool Empty => _lines.Count == 0;

    /// <summary>Whether there is a reading, the one time the panel shows in the always-on mode.</summary>
    public bool Showing => !Empty;

    /// <summary>Shows the reading the app sent; null as the link goes.</summary>
    public void Show(AppMessage.TripFuelReading? reading)
    {
        var was = Showing;
        var kinds = reading?.Kinds ?? [];
        var lines = kinds.Select(Line).ToList();
        if (lines.SequenceEqual(_lines))
        {
            return;
        }

        Lines = lines;
        if (was != Showing)
        {
            ShowingChanged?.Invoke();
        }
    }

    /// <summary>
    /// A kind's line: "Trip hydrogen: usually 18 % of the tank, 41 % left after (most 26 %, 33 % left)", with "runs
    /// dry" in place of a share left below 0.
    /// </summary>
    public static TripFuelLine Line(TripFuelKind kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        var name = kind.Kind == FuelName.Hydrogen ? "hydrogen" : "quantum fuel";
        var text = string.Create(
            CultureInfo.InvariantCulture,
            $"Trip {name}: usually {Share(kind.UsualShare)} of the tank, {Left(kind.LeftAfterUsual)}{(kind.LeftAfterUsual < 0 ? "" : " after")} (most {Share(kind.MostShare)}, {Left(kind.LeftAfterMost)})");
        var warning = kind.Verdict switch
        {
            TripVerdict.NotEnough => "Not enough",
            TripVerdict.Tight => "Tight",
            _ => null,
        };
        return new TripFuelLine(text, warning);
    }

    private static string Share(double share) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Round(share * 100, MidpointRounding.AwayFromZero):0} %");

    private static string Left(double left) => left < 0 ? "runs dry" : $"{Share(left)} left";
}
