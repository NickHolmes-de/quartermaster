using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Mags.Protocol;
using MagsUI.Link;

namespace MagsUI;

/// <summary>
/// The UI's Avalonia application: it opens the settings' window, unless it was started for the overlay alone, runs the
/// link to the background app, shows each change of the link's state in the window, and shows or hides the overlay as
/// the app says. It ends once neither is shown (docs/app.md "The UI Executable").
/// </summary>
internal sealed partial class App : Application
{
    private readonly StatusModel _model = new();
    private readonly OverlayModel _overlayModel = new();
    private OverlayFollower _follower = new(startedForOverlay: false);
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private MainWindow? _window;
    private OverlayWindow? _overlay;
    private BackgroundLink? _link;
    private CancellationToken _token;

    // Set once the process has been told to end, so that it is told once.
    private bool _ending;

    // The link's state as last posted to the UI thread.
    private LinkState _linkState = new Reaching();

    /// <summary>Called on the UI thread as the app exits.</summary>
    public Action? Exiting { get; init; }

    /// <summary>Whether the UI was started for the overlay alone (<see cref="Contract.OverlayArgument"/>), with no window.</summary>
    public bool OverlayOnly { get; init; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _desktop = desktop;
            _follower = new OverlayFollower(startedForOverlay: OverlayOnly);

            // The process ends when neither the window nor the overlay is shown, not with the last window closed, since
            // the overlay is hidden rather than closed and a UI started for the overlay has no window to close.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            // The link ends as the app exits; the process ends with it.
            var stop = new CancellationTokenSource();
            var link = BackgroundLink.ForTheBackgroundApp();
            _link = link;
            _token = stop.Token;
            desktop.Exit += (_, _) =>
            {
                stop.Cancel();
                stop.Dispose();
                link.Dispose();
                Exiting?.Invoke();
            };

            link.Changed += state => Dispatcher.UIThread.Post(() => LinkChanged(state));
            link.SettingsChanged += settings => Dispatcher.UIThread.Post(() => _model.ShowCallouts(settings.Callouts));
            link.AppStateChanged += state => Dispatcher.UIThread.Post(() => _overlayModel.Show(state));
            link.OverlayChanged += state => Dispatcher.UIThread.Post(() =>
            {
                _follower.AppSaid(state.Shown);
                ShowOverlay();
            });
            link.CloseAsked += () => Dispatcher.UIThread.Post(Close);
            _model.CalloutsRequested += on => _ = RequestCalloutsAsync(on);
            if (!OverlayOnly)
            {
                OpenWindow();
            }

            _ = Task.Run(() => link.RunAsync(_token));
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Opens the window, or brings it forward, as a second start asks; may be called on any thread.</summary>
    public void BringForward() => Dispatcher.UIThread.Post(OpenWindow);

    /// <summary>On the UI thread: opens the settings' window, or brings it forward when it is open.</summary>
    private void OpenWindow()
    {
        // A UI the app asked to close opens nothing, so that it ends.
        if (_follower.Closing)
        {
            return;
        }

        if (_window is not null)
        {
            _window.BringForward();
            return;
        }

        _window = new MainWindow { DataContext = _model };
        _window.Closed += (_, _) =>
        {
            _window = null;
            EndIfNothingLeft();
        };
        _window.Show();
    }

    /// <summary>
    /// On the UI thread: the app asked the UI to close, as before it applies an update. The window is closed and the
    /// overlay hidden, and the process ends.
    /// </summary>
    private void Close()
    {
        _follower.CloseAsked();
        _window?.Close();
        ShowOverlay();
    }

    /// <summary>On the UI thread: the link changed state.</summary>
    private void LinkChanged(LinkState state)
    {
        _linkState = state;
        _model.Status = state.Text;
        if (state.Value is not Connected)
        {
            _model.ForgetCallouts();
            _overlayModel.Show(null);
        }

        _follower.LinkChanged(state);
        ShowOverlay();
    }

    /// <summary>On the UI thread: shows or hides the overlay as the app last said, then ends the process if nothing is left.</summary>
    private void ShowOverlay()
    {
        if (_follower.Shown)
        {
            _overlay ??= new OverlayWindow { DataContext = _overlayModel };
            if (!_overlay.IsVisible)
            {
                _overlay.ShowInCorner();
            }
        }
        else
        {
            _overlay?.Hide();
        }

        EndIfNothingLeft();
    }

    /// <summary>On the UI thread: ends the process when neither the window nor the overlay is shown, nor asked for.</summary>
    private void EndIfNothingLeft()
    {
        if (!_ending && _follower.NothingLeft(_window is not null, _linkState))
        {
            _ending = true;
            _desktop?.Shutdown();
        }
    }

    // A flip no app was connected to take is put back, since the switch shows what the app holds.
    private async Task RequestCalloutsAsync(bool on)
    {
        if (_link is not { } link || !await link.SendAsync(new UiMessage.SetCallouts(on), _token))
        {
            Dispatcher.UIThread.Post(() => _model.PutCalloutsBack(!on));
        }
    }
}
