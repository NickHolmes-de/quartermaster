using System.ComponentModel;
using Mags.Protocol;
using Mags.Protocol.Text;

namespace MagsUI.Overlay;

/// <summary>
/// What the status panel shows, which its view binds to with compiled bindings: its first line so far, what the
/// background app is doing, from its last <see cref="AppMessage.AppState"/> (docs/overlay.md "The Status Panel"). The
/// game's channel is its folder's name, text the UI did not write, so it is cleaned before it is shown (GAME-22). It
/// changes only as a state comes, so that the panel draws nothing at rest.
/// </summary>
internal sealed class StatusPanelModel : INotifyPropertyChanged
{
    private string _reading = Text(null);

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The first line's text.</summary>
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
    public void Show(AppMessage.AppState? state) => Reading = Text(state?.Activity);

    /// <summary>The first line's text for <paramref name="activity"/>, with the game's channel, cleaned, while recording.</summary>
    public static string Text(AppActivity? activity) => activity switch
    {
        AppActivity.Recording { Channel: { Length: > 0 } channel } => $"Recording · {UnsafeCharacters.Replace(channel)}",
        AppActivity.Recording => "Recording",
        AppActivity.LedgerProblem => "The ledger can't be written",
        AppActivity.Waiting => "Waiting for the game",
        null => "Not connected",
    };
}
