using System.ComponentModel;
using System.Globalization;
using Mags.Protocol;

namespace MagsUI.Overlay;

/// <summary>
/// What the hydrogen panel shows (docs/overlay.md "Hydrogen"): the whole minutes of hydrogen left at this burn, from the
/// background app's last <see cref="AppMessage.HydrogenReading"/>, below 2 minutes as "under 2 min". It changes only as
/// a reading comes, so that the panel draws nothing at rest.
/// </summary>
internal sealed class HydrogenPanelModel : INotifyPropertyChanged
{
    /// <summary>The minutes below which the panel says "under 2 min" rather than a figure.</summary>
    public const int UnderMinutes = 2;

    private string _text = Text(null);

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised as the panel turns to have a reading or to have none, so that its window shows or hides.</summary>
    public event Action? ShowingChanged;

    /// <summary>The panel's line.</summary>
    public string Reading
    {
        get => _text;
        private set
        {
            if (_text == value)
            {
                return;
            }

            _text = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Reading)));
        }
    }

    /// <summary>Whether there is a reading, the one time the panel shows in the always-on mode.</summary>
    public bool Showing { get; private set; }

    /// <summary>Shows the reading the app sent; null as the link goes.</summary>
    public void Show(AppMessage.HydrogenReading? reading)
    {
        var minutes = reading?.Minutes;
        Reading = Text(minutes);
        if (Showing != minutes is not null)
        {
            Showing = minutes is not null;
            ShowingChanged?.Invoke();
        }
    }

    /// <summary>The line for <paramref name="minutes"/>; with none, what the interactive mode shows.</summary>
    public static string Text(int? minutes) => minutes switch
    {
        null => "Hydrogen: no reading at this burn",
        < UnderMinutes => "Hydrogen: under 2 min at this burn",
        { } whole => string.Create(CultureInfo.InvariantCulture, $"Hydrogen: {whole} min at this burn"),
    };
}
