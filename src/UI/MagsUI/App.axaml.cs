using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Mags.Protocol;
using MagsUI.Link;

namespace MagsUI;

/// <summary>
/// The UI's Avalonia application: it opens the window, runs the link to the background app while the window is open,
/// and shows each change of the link's state in it.
/// </summary>
internal sealed partial class App : Application
{
    private MainWindow? _window;

    /// <summary>Called on the UI thread as the app exits.</summary>
    public Action? Exiting { get; init; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var model = new StatusModel();
            _window = new MainWindow { DataContext = model };
            desktop.MainWindow = _window;
            // The link ends as the app exits; the process ends with it.
            var stop = new CancellationTokenSource();
            var link = BackgroundLink.ForThisSession();
            desktop.Exit += (_, _) =>
            {
                stop.Cancel();
                stop.Dispose();
                link.Dispose();
                Exiting?.Invoke();
            };

            link.Changed += state => Dispatcher.UIThread.Post(() =>
            {
                model.Status = state.Text;
                if (state.Value is not Connected)
                {
                    model.ForgetCallouts();
                }
            });
            link.SettingsChanged += settings => Dispatcher.UIThread.Post(() => model.ShowCallouts(settings.Callouts));
            var token = stop.Token;
            model.CalloutsRequested += on => _ = RequestCalloutsAsync(on);
            _ = Task.Run(() => link.RunAsync(token));

            // A flip no app was connected to take is put back, since the switch shows what the app holds.
            async Task RequestCalloutsAsync(bool on)
            {
                if (!await link.SendAsync(new SetCallouts(on), token))
                {
                    Dispatcher.UIThread.Post(() => model.PutCalloutsBack(!on));
                }
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Brings the window forward, as a second start asks; may be called on any thread.</summary>
    public void BringForward() => Dispatcher.UIThread.Post(() => _window?.BringForward());
}
