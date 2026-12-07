using System.ComponentModel;
using Mags.Protocol;

namespace MagsUI;

/// <summary>
/// What the overlay shows, which it binds to with compiled bindings: one reading so far, what the background app is
/// doing, from its last <see cref="AppState"/>.
/// </summary>
internal sealed class OverlayModel : INotifyPropertyChanged
{
    private string _reading = Text(null);

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The reading's text.</summary>
    public string Reading
    {
        get => _reading;
        private set
        {
            if (_reading == value)
            {
                return;
            }

            _reading = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Reading)));
        }
    }

    /// <summary>Shows the app's state it sent; null when none has come since the link last connected.</summary>
    public void Show(AppState? state) => Reading = Text(state);

    /// <summary>The reading's text for <paramref name="state"/>, with the game's channel while recording.</summary>
    public static string Text(AppState? state) => state switch
    {
        { Activity: AppActivity.Recording, Channel: { Length: > 0 } channel } => $"Recording · {channel}",
        { Activity: AppActivity.Recording } => "Recording",
        { Activity: AppActivity.LedgerProblem } => "The ledger can't be written",
        { Activity: AppActivity.Waiting } => "Waiting for the game",
        _ => "Not connected",
    };
}
