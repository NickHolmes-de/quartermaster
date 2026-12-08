using System.ComponentModel;
using System.Runtime.CompilerServices;
using Mags.Protocol;
using Mags.Protocol.Text;
using MagsUI.Pages;

namespace MagsUI.Overlay;

/// <summary>
/// What the status panel shows, which its view binds to with compiled bindings (docs/overlay.md "The Status Panel"): its
/// first line, what the background app is doing, from its last <see cref="AppMessage.AppState"/>; and, in the
/// interactive mode, the Status page's lines in its same words (<see cref="StatusWords"/>): the game and its build,
/// telemetry, what the build offers, voice with its notes, and the ledger. No action: those stay on the settings window
/// and the tray (ADR 0052). Text the UI did not write is cleaned before it is shown (GAME-22). It changes only as a state
/// comes or the mode changes, so that the panel draws nothing at rest.
/// </summary>
internal sealed class StatusPanelModel : INotifyPropertyChanged
{
    private string _reading = Text(null);
    private string _game = StatusWords.Game(null);
    private string _telemetry = StatusWords.Telemetry(null);
    private string _offer = StatusWords.Offer(null);
    private string _voice = StatusWords.Voice(null);
    private string _ledger = StatusWords.Ledger(null);
    private bool _whole;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The first line's text.</summary>
    public string Reading
    {
        get => _reading;
        private set => Set(ref _reading, value);
    }

    /// <summary>The game, in the Status page's words.</summary>
    public string GameText
    {
        get => _game;
        private set => Set(ref _game, value);
    }

    /// <summary>The telemetry service, in the Status page's words.</summary>
    public string TelemetryText
    {
        get => _telemetry;
        private set => Set(ref _telemetry, value);
    }

    /// <summary>What the build offers, in the Status page's words.</summary>
    public string OfferText
    {
        get => _offer;
        private set => Set(ref _offer, value);
    }

    /// <summary>Voice with its notes, in the Status page's words.</summary>
    public string VoiceText
    {
        get => _voice;
        private set => Set(ref _voice, value);
    }

    /// <summary>The ledger, in the Status page's words.</summary>
    public string LedgerText
    {
        get => _ledger;
        private set => Set(ref _ledger, value);
    }

    /// <summary>
    /// Whether the panel shows its every line, as in the interactive mode, or its first line alone, as in the always-on
    /// mode, where it shows only while the ledger can't be written, with no other line.
    /// </summary>
    public bool Whole
    {
        get => _whole;
        set => Set(ref _whole, value);
    }

    /// <summary>
    /// Whether the ledger can't be written, the one state the panel shows in the always-on mode for, so that the
    /// problem that costs the player their record is seen over the game.
    /// </summary>
    public bool LedgerProblem { get; private set; }

    /// <summary>Shows the app's state it sent; null when none has come since the link last connected.</summary>
    public void Show(AppMessage.AppState? state)
    {
        LedgerProblem = state?.Activity is AppActivity.LedgerProblem;
        Reading = Text(state?.Activity);
        GameText = StatusWords.Game(state?.Activity);
        LedgerText = StatusWords.Ledger(state?.Activity);
    }

    /// <summary>Shows the telemetry's state it sent; null when none has come since the link last connected.</summary>
    public void ShowTelemetry(AppMessage.TelemetryState? telemetry)
    {
        TelemetryText = StatusWords.Telemetry(telemetry);
        OfferText = StatusWords.Offer(telemetry);
    }

    /// <summary>Shows voice's state it sent; null when none has come since the link last connected.</summary>
    public void ShowVoice(AppMessage.VoiceState? voice) => VoiceText = StatusWords.Voice(voice);

    /// <summary>The first line's text for <paramref name="activity"/>, with the game's channel, cleaned, while recording.</summary>
    public static string Text(AppActivity? activity) => activity switch
    {
        AppActivity.Recording { Channel: { Length: > 0 } channel } => $"Recording · {UnsafeCharacters.Replace(channel)}",
        AppActivity.Recording => "Recording",
        AppActivity.LedgerProblem => "The ledger can't be written",
        AppActivity.Waiting => "Waiting for the game",
        null => "Not connected",
    };

    private void Set<T>(ref T field, T value, [CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
