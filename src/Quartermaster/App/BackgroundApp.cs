using System.Diagnostics;
using System.Runtime.InteropServices;
using Quartermaster.App.Native;
using Quartermaster.Game;
using Quartermaster.Game.GameLog;
using Quartermaster.Game.Telemetry;
using Quartermaster.Game.Telemetry.Grpc;
using Quartermaster.GameState;
using Quartermaster.Ledger;
using Quartermaster.Logging;
using Quartermaster.Scheduling;

namespace Quartermaster.App;

/// <summary>
/// The tray icon, as far as the app needs it, so that a test stands in for the window.
/// </summary>
internal interface ITray
{
    /// <summary>Shows the icon and runs until <see cref="Close"/>, on the thread that calls it.</summary>
    void Run(string tooltip);

    /// <summary>Shows a new tooltip; any thread.</summary>
    void SetTooltip(string text);

    /// <summary>Removes the icon and ends <see cref="Run"/>; any thread.</summary>
    void Close();
}

/// <summary>
/// The background app's composition root (docs/app.md "The Wiring"): builds every part by hand and starts them
/// in order. While the game is not running, only the detection's check runs, every 5 seconds. When the game
/// starts, it tails <c>Game.log</c> and connects to the telemetry; when the game exits, it stops both. The
/// recorder turns what happens into the ledger's records and the writer appends them after each batch of the dispatcher.
/// </summary>
internal sealed class BackgroundApp : IDisposable
{
    private readonly AppLog _log;
    private readonly SettingsStore _store;
    private readonly StartWithWindows _startup;
    private readonly ITray _tray;
    private readonly Action<string> _openFolder;
    private readonly Action<string> _openCommand;
    private readonly string _folder;

    private readonly Dispatcher _dispatcher;
    private readonly Scheduler _scheduler;
    private readonly GameDetection _detection;
    private readonly GameLogSource _gameLog;
    private readonly TelemetryRun _run;
    private readonly LedgerWriter _writer;
    private readonly Recorder _recorder;
    private readonly TelemetryConnection _connection;
    private readonly List<IDisposable> _readingSubscriptions = [];

    private readonly CancellationTokenSource _schedulerStop = new();

    // The dispatcher's loop, once RunAsync has started it, so that a shutdown that began earlier waits for it.
    private readonly TaskCompletionSource<Task> _dispatcherRun = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Lazy<Task> _shutdown;

    private Settings _settings;

    // On the dispatcher: set by the shutdown's first step, so that the start, posted later, does nothing.
    private bool _stopped;
    private volatile bool _startsWithWindows;

    /// <param name="process">Finds the game's process.</param>
    /// <param name="folder">The app's folder, whose <c>cache</c> holds the telemetry definitions.</param>
    /// <param name="openFolder">Opens a folder for the player, as Explorer does.</param>
    /// <param name="openCommand">Opens one of the executable's console commands in a terminal for the player, as <see cref="OpenInTerminal"/> does; the real one when null.</param>
    public BackgroundApp(
        AppLog log,
        Settings settings,
        SettingsStore store,
        IGameProcess process,
        StartWithWindows startup,
        ITray tray,
        Action<string> openFolder,
        string folder,
        Action<string>? openCommand = null)
    {
        _openCommand = openCommand ?? OpenInTerminal;
        _log = log;
        _settings = settings;
        _startsWithWindows = settings.StartWithWindows;
        _store = store;
        _startup = startup;
        _tray = tray;
        _openFolder = openFolder;
        _folder = folder;
        _shutdown = new Lazy<Task>(ShutdownCoreAsync);

        _dispatcher = new Dispatcher(log);
        _scheduler = new Scheduler(_dispatcher, TimeProvider.System, log);
        var layer = new GameStateLayer(GameSignals.All, log, GameReadings.All);

        _detection = new GameDetection(_scheduler, layer, process, TimeProvider.System, log);

        // The folder while the game runs: from its process's path, or else the setting, for when Windows
        // refuses the path. Null while the game is absent, as TelemetryRun expects.
        GameInstall? Install() =>
            _detection.IsRunning ? _detection.Install ?? GameInstall.FromSetting(_settings.GameFolder) : null;

        _gameLog = new GameLogSource(_scheduler, layer, Install, () => _detection.StartedAt, log);

        _writer = new LedgerWriter(Path.Combine(folder, LedgerFile.FileName), Task.Delay, log);
        _writer.FailingChanged += () => _tray.SetTooltip(Status().Tooltip);
        // The recorder takes every source through its own input, each translated by an adapter of LedgerInput
        // (ADR 0010), so that the ledger knows no source.
        _recorder = new Recorder(_writer, TimeProvider.System, _scheduler);
        _gameLog.EventRead += line =>
        {
            if (LedgerInput.Log(line) is { } input)
            {
                _recorder.Take(input);
            }
        };

        var definitions = new TelemetryDefinitions(Path.Combine(folder, "cache"), log);
        var feed = new TelemetryFeed(
            _dispatcher.Post,
            new TelemetrySignalSource(layer, GameSignals.Effects, log),
            layer.Readings,
            TimeProvider.System,
            (facts, time) =>
            {
                foreach (var input in LedgerInput.Frame(facts, time))
                {
                    _recorder.Take(input);
                }
            },
            log);

        _readingSubscriptions.AddRange(LedgerInput.SubscribeReadings(layer, _recorder.Take));
        _connection = new TelemetryConnection(
            async (install, token) => (await definitions.LoadAsync(install, token)).Schema,
            TelemetryPorts.For,
            GrpcClient.Loopback,
            Task.Delay,
            feed.Frame,
            log);
        _connection.Answered += (_, _) => _dispatcher.Post(() => _recorder.Take(new StreamChanged(Up: true)));
        _connection.StreamEnded += () =>
        {
            feed.Ended();
            _dispatcher.Post(() => _recorder.Take(new StreamChanged(Up: false)));
        };

        // Nothing subscribes to the layer until the recorder exists, so the stream is asked for
        // outright while the game runs.
        _run = new TelemetryRun(layer, Install, () => true, _connection.Start, _connection.Stop, Task.Delay, _dispatcher.Post);

        _detection.Changed += () =>
        {
            _recorder.Take(LedgerInput.Detection(_detection, GameVersion.Read));
            _gameLog.Update();
            _run.Update();
            _tray.SetTooltip(Status().Tooltip);
        };
    }

    /// <summary>Whether the tray menu's "Start with Windows" is checked.</summary>
    public bool StartsWithWindows => _startsWithWindows;

    /// <summary>
    /// The executable's background app: takes the one-instance guard, opens the log, reads the settings, and
    /// runs the app with its tray icon. Returns 0 at once when the app already runs, and 1 when it failed.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static async Task<int> StartAsync()
    {
        using var guard = SingleInstance.TryAcquire();
        if (guard is null)
        {
            return 0;
        }

        using var log = AppLog.Open(AppFolder.Path);
        log.Info($"Quartermaster {Version()} started");
        try
        {
            var store = new SettingsStore(Path.Combine(AppFolder.Path, SettingsStore.FileName), log);
            var settings = store.Load();
            log.DebugEnabled = settings.Debug;
            ProcessSettings.KeepOutOfTheWay(log);

            var startup = new StartWithWindows(new RegistryRunKey(), Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Quartermaster.exe"), log);
            startup.Apply(settings.StartWithWindows);

            BackgroundApp? app = null;
            var tray = new TrayWindow(
                log,
                () => app!.StartsWithWindows,
                command => app!.Command(command),
                () => app!.EndSession());
            app = new BackgroundApp(log, settings, store, new WindowsGameProcess(), startup, new TrayAdapter(tray), OpenInExplorer, AppFolder.Path);

            // When the app was started from a terminal: SIGINT is Ctrl+C or Ctrl+Break, SIGHUP the console
            // closing, and SIGTERM logoff or shutdown. Windows ends the process once the handler of the last two
            // returns, so that they wait for the steps, as the end of the Windows session does.
            using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, context =>
            {
                context.Cancel = true;
                _ = app.ShutdownAsync();
            });
            using var hangUp = PosixSignalRegistration.Create(PosixSignal.SIGHUP, _ => app.EndSession());
            using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, _ => app.EndSession());

            // An exception that reaches the top of a thread is logged (DATA-6), and the steps run before the
            // runtime ends the process. One in a task nothing awaited is logged, and the app goes on.
            UnhandledExceptionEventHandler unhandled = (_, e) =>
            {
                if (e.ExceptionObject is Exception exception)
                {
                    log.Error("An exception reached the top", exception);
                }

                app.EndSession();
            };
            EventHandler<UnobservedTaskExceptionEventArgs> unobserved = (_, e) =>
            {
                log.Error("An exception in a task was never observed", e.Exception);
                e.SetObserved();
            };
            AppDomain.CurrentDomain.UnhandledException += unhandled;
            TaskScheduler.UnobservedTaskException += unobserved;

            try
            {
                return await app.RunAsync();
            }
            finally
            {
                AppDomain.CurrentDomain.UnhandledException -= unhandled;
                TaskScheduler.UnobservedTaskException -= unobserved;
                app.Dispose();
            }
        }
        catch (Exception e)
        {
            log.Error("The app failed to start", e);
            return 1;
        }
    }

    /// <summary>
    /// Runs the app until it is shut down: starts the loops and the detection, and keeps the tray icon on
    /// its own thread. Returns 0, or 1 when something failed that ended the app. A shutdown that begins before the
    /// tray icon exists ends it all the same: the start is skipped, and the tray is not started.
    /// </summary>
    public async Task<int> RunAsync()
    {
        var exitCode = 0;

        // The loops run before the ledger is read, so that a shutdown that begins meanwhile takes its steps.
        var dispatcher = Task.Run(() => _dispatcher.RunAsync(_writer.WriteAsync, CancellationToken.None));
        _dispatcherRun.SetResult(dispatcher);
        var scheduler = Task.Run(() => RunSchedulerAsync());

        var load = await LoadLedgerAsync();

        // One item, so that the recorder resumes before the detection starts, and neither runs once the
        // shutdown's first step has.
        _dispatcher.Post(() =>
        {
            if (!_stopped)
            {
                _recorder.Resume(load.Records);
                _detection.Start();
            }
        });

        if (!_shutdown.IsValueCreated)
        {
            try
            {
                await Task.Factory.StartNew(
                    () => _tray.Run(AppStatus.Idle.Tooltip),
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default);
            }
            catch (Exception e)
            {
                _log.Error("The tray icon failed", e);
                exitCode = 1;
            }
        }

        await ShutdownAsync();
        await dispatcher;
        await scheduler;
        return exitCode;
    }

    /// <summary>
    /// A choice from the tray menu, called on the UI thread: the work is posted to the dispatcher, so that
    /// state stays there.
    /// </summary>
    public void Command(TrayCommand command)
    {
        switch (command)
        {
            case TrayCommand.StartWithWindows:
                _dispatcher.Post(ToggleStartWithWindows);
                break;
            case TrayCommand.OpenDataFolder:
                _dispatcher.Post(() => _openFolder(_folder));
                break;
            case TrayCommand.Report:
                _dispatcher.Post(() => _openCommand(Reports.ReportCommand.Name));
                break;
            case TrayCommand.LabelEntries:
                _dispatcher.Post(() => _openCommand(Labelling.LabelCommand.Name));
                break;
            case TrayCommand.Quit:
                _ = ShutdownAsync();
                break;
        }
    }

    /// <summary>
    /// Windows is ending the session or closing the console: shuts down and waits for it, for up to 5 seconds,
    /// since Windows ends the process once this returns.
    /// </summary>
    public void EndSession() => ShutdownAsync().Wait(TimeSpan.FromSeconds(5));

    /// <summary>
    /// Stops the app, whichever way it ended (docs/app.md "Shutting Down"); the steps run once, and a second
    /// call waits for the same ones.
    /// </summary>
    public Task ShutdownAsync() => _shutdown.Value;

    public void Dispose()
    {
        _connection.Dispose();
        foreach (var subscription in _readingSubscriptions)
        {
            subscription.Dispose();
        }

        _schedulerStop.Dispose();
    }

    private static string Version() =>
        typeof(BackgroundApp).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), inherit: false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()?.InformationalVersion ?? "unknown version";

    private AppStatus Status() =>
        _writer.IsFailing ? AppStatus.LedgerProblem :
        _detection.IsRunning ? new AppStatus(AppState.Recording, _detection.Install?.Channel) : AppStatus.Idle;

    private void ToggleStartWithWindows()
    {
        _settings = _settings with { StartWithWindows = !_settings.StartWithWindows };
        _store.Save(_settings);
        _startup.Apply(_settings.StartWithWindows);
        _startsWithWindows = _settings.StartWithWindows;
    }

    /// <summary>
    /// Reads the ledger once at the start, so that the recorder knows what it holds and the log says how many records were
    /// set aside (DATA-9). A ledger that can't be read is an empty one for the recorder, which only appends.
    /// </summary>
    private async Task<LedgerLoad> LoadLedgerAsync()
    {
        try
        {
            var load = await LedgerFile.ReadAsync(Path.Combine(_folder, LedgerFile.FileName), Task.Delay, CancellationToken.None);
            _log.Info($"The ledger holds {load.Records.Count} records, and {load.SetAside} were set aside");
            return load;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.Warning($"The ledger can't be read: {e.GetType().Name}");
            return new LedgerLoad([], 0);
        }
    }

    private async Task RunSchedulerAsync()
    {
        try
        {
            await _scheduler.RunAsync(_schedulerStop.Token);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task ShutdownCoreAsync()
    {
        try
        {
            // 1. Nothing new is read: the detection stops, Game.log is read once more and stops, and the
            // telemetry connection stops.
            await _schedulerStop.CancelAsync();
            var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _dispatcher.Post(() =>
            {
                try
                {
                    _stopped = true;
                    _detection.Stop();
                    _gameLog.Stop();
                    _connection.Stop();
                    _recorder.Stop();
                }
                finally
                {
                    stopped.SetResult();
                }
            });
            await stopped.Task;

            // The frames the connection already decoded are posted before the dispatcher completes.
            await _connection.Running.WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (Exception e)
        {
            _log.Error("The app did not stop cleanly", e);
        }
        finally
        {
            // 3. The dispatcher completes: the items already posted run, and the last batch is written.
            _dispatcher.Complete();
            try
            {
                var run = await _dispatcherRun.Task.WaitAsync(TimeSpan.FromSeconds(4));
                await run.WaitAsync(TimeSpan.FromSeconds(4));
            }
            catch (Exception e) when (e is TimeoutException or OperationCanceledException)
            {
                _log.Warning("The last records were not written in time");
            }

            _log.Info($"The app stopped, with {_writer.Written} records written and {_writer.Unwritten} left unwritten");
            _tray.Close();
        }
    }

    private static void OpenInExplorer(string folder) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = false })?.Dispose();

    /// <summary>
    /// Runs one of the executable's console commands, with <c>--keep-open</c>, in a window of its own, which Windows
    /// opens in the player's default terminal (docs/app.md "The Console Commands").
    /// </summary>
    private static void OpenInTerminal(string command)
    {
        if (Environment.ProcessPath is not { } executable)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(executable, $"{command} {Reports.ReportCommand.KeepOpen}") { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // The player asked for a window and none opened; the menu offers it again.
        }
    }

    /// <summary>The window, as the app sees it.</summary>
    private sealed class TrayAdapter(TrayWindow window) : ITray
    {
        public void Run(string tooltip) => window.Run(tooltip);

        public void SetTooltip(string text) => window.SetTooltip(text);

        public void Close() => window.Close();
    }
}
