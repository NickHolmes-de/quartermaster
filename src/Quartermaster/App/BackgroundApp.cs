using System.Runtime.InteropServices;
using Quartermaster.App.Native;
using Quartermaster.Game;
using Quartermaster.Game.Bindings;
using Quartermaster.Game.GameLog;
using Quartermaster.Game.Input;
using Quartermaster.Game.Telemetry;
using Quartermaster.Game.Telemetry.Decoding;
using Quartermaster.Game.Telemetry.Grpc;
using Quartermaster.Game.Telemetry.Layer;
using Quartermaster.GameState;
using Quartermaster.Ledger;
using Quartermaster.Logging;
using Quartermaster.Places;
using Quartermaster.Scheduling;
using Quartermaster.Voice;
using Quartermaster.Voice.Commands;
using Quartermaster.Voice.Keys;
using Quartermaster.Voice.Llm;
using Quartermaster.Voice.Native;
using Quartermaster.Voice.Phrases;
using Quartermaster.Voice.Recognition;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.App;

/// <summary>
/// The tray icon, as far as the app needs it, so that a test stands in for the window.
/// </summary>
internal interface ITray
{
    /// <summary>
    /// Shows the icon and runs until <see cref="Close"/>, on the thread that calls it, handing the player's choices to
    /// <paramref name="commands"/>.
    /// </summary>
    void Run(string tooltip, IAppCommands commands);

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
internal sealed class BackgroundApp : IAppCommands, IDisposable
{
    private readonly AppLog _log;
    private readonly SettingsStore _store;
    private readonly StartWithWindows _startup;
    private readonly ITray _tray;
    private readonly ILauncher _launcher;
    private readonly string _folder;

    private readonly Dispatcher _dispatcher;
    private readonly GameDetection _detection;
    private readonly GameLogSource _gameLog;
    private readonly TelemetryRun _run;
    private readonly LedgerWriter _writer;
    private readonly Recorder _recorder;

    // What the game shows now for the next trip, from the recorder's own input (docs/ledger.md "The Fuel a Leg Usually Takes").
    private readonly CurrentTrip _trip = new();
    private readonly TelemetryConnection _connection;
    private readonly AppShutdown _shutdown;
    private readonly List<IDisposable> _readingSubscriptions = [];
    private readonly PushToTalk _pushToTalk;
    private readonly SettingsChatMute _mute;
    private readonly TelemetryActions _actions;
    private readonly InputQueue _queue;
    private readonly CommandRunner _commands;
    private readonly Speaker _speaker;
    private readonly LlmSender _llm;
    private readonly Answers _answers;
    private readonly Callouts _callouts = new();
    private readonly CalloutClock _calloutClock;
    private readonly HydrogenEndurance _hydrogen = new();
    private readonly DebriefTriggers _debriefs;
    private readonly CollectionCounts _collections;

    // The store of places and whether it needs updating, on the dispatcher; the flag the tray's menu reads, from any thread.
    private readonly PlacesStatus _places;
    private readonly FileSystemWatcher? _placesWatcher;
    private volatile bool _placesNeedUpdate;

    // The balance last read, so that a rise is a credit; on the dispatcher only.
    private double? _balance;
    private readonly DebriefWaits _debriefWaits;

    // The last frame's ship, and whether the player sat as its pilot and had landed, so that a change restarts the
    // hydrogen's measuring; on the dispatcher only.
    private string? _ship;
    private bool _pilot;
    private bool _landed;

    private readonly IKeyStore _keys;

    // The speaker's last start or stop, run one after another off the dispatcher (SpeakerThen).
    private readonly Lock _speakerGate = new();
    private Task _speakerWork = Task.CompletedTask;

    // Changed on the dispatcher; read by the tray's menu on its own thread (CalloutsOn, DebriefsOn).
    private volatile Settings _settings;
    private volatile bool _startsWithWindows;

    // Whether the LLM's key was set at voice's last switch-on, for the note on voice's line; read again at each.
    private volatile bool _answerKeySet = true;

    /// <param name="process">Finds the game's process.</param>
    /// <param name="launcher">Opens Explorer and the console commands for the player.</param>
    /// <param name="folder">The app's folder, whose <c>cache</c> holds the telemetry definitions.</param>
    /// <param name="voice">The devices voice reads and sends to.</param>
    public BackgroundApp(
        AppLog log,
        Settings settings,
        SettingsStore store,
        IGameProcess process,
        StartWithWindows startup,
        ITray tray,
        ILauncher launcher,
        string folder,
        VoiceParts voice)
    {
        _log = log;
        _settings = settings;
        _startsWithWindows = settings.StartWithWindows;
        _store = store;
        _startup = startup;
        _tray = tray;
        _launcher = launcher;
        _folder = folder;

        _dispatcher = new Dispatcher(log);
        _places = new PlacesStatus(folder, log);
        _collections = new CollectionCounts(log, TimeProvider.System);
        var scheduler = new Scheduler(_dispatcher, TimeProvider.System, log);
        _calloutClock = new CalloutClock(scheduler, TimeProvider.System, Callout);
        var layer = new GameStateLayer(GameSignals.All, log, GameReadings.All);

        _detection = new GameDetection(scheduler, layer, process, TimeProvider.System, log);

        // The folder while the game runs: from its process's path, or else the setting, for when Windows
        // refuses the path. Null while the game is absent, as TelemetryRun expects.
        GameInstall? Install() =>
            _detection.IsRunning ? _detection.Install ?? GameInstall.FromSetting(_settings.GameFolder) : null;

        _gameLog = new GameLogSource(scheduler, layer, Install, () => _detection.StartedAt, log);

        _writer = new LedgerWriter(Path.Combine(folder, LedgerFile.FileName), Task.Delay, log);
        _writer.FailingChanged += PostTooltip;
        // The recorder takes every source through its own input, each translated by an adapter of LedgerInput
        // (ADR 0010), so that the ledger knows no source.
        _recorder = new Recorder(_writer, TimeProvider.System, scheduler);
        _gameLog.EventRead += line =>
        {
            if (LedgerInput.Log(line) is { } input)
            {
                Record(input);
            }
        };

        var definitions = new TelemetryDefinitions(Path.Combine(folder, AppFolder.CacheName), log);
        var feed = new TelemetryFeed(
            _dispatcher.Post,
            new TelemetrySignalSource(layer, GameSignals.Effects, log),
            layer.Readings,
            TimeProvider.System,
            (facts, time) =>
            {
                Frame(facts, time);
                foreach (var input in LedgerInput.Frame(facts, time))
                {
                    Record(input);
                }
            },
            log);

        _readingSubscriptions.AddRange(LedgerInput.SubscribeReadings(layer, Record));
        _connection = new TelemetryConnection(
            async (install, token) => (await definitions.LoadAsync(install, token)).Schema,
            TelemetryPorts.For,
            GrpcClient.Loopback,
            Task.Delay,
            feed.Frame,
            log);
        _connection.Answered += (_, _) => _dispatcher.Post(() =>
        {
            Record(new StreamChanged(Up: true));
            _calloutClock.Stream(up: true);
        });

        // The actions the telemetry service takes, read when it first answers and forgotten at the game's stop, so that
        // the input queue sends an action through it where it can (docs/bindings.md "Sending").
        _actions = new TelemetryActions(GrpcClient.Loopback, log);
        _connection.Answered += _actions.Answered;
        _connection.StreamEnded += () =>
        {
            feed.Ended();
            _dispatcher.Post(StreamDown);
            _dispatcher.Post(() => Record(new StreamChanged(Up: false)));
        };

        // Nothing subscribes to the layer until the recorder exists, so the stream is asked for
        // outright while the game runs.
        _run = new TelemetryRun(layer, Install, () => true, _connection.Start, _connection.Stop, Task.Delay, _dispatcher.Post);

        // Each part's step on its own, so that one that throws still leaves the game's run tailed and streamed.
        _detection.Changed += () =>
        {
            if (!_detection.IsRunning)
            {
                AppShutdown.Guarded(log, "Forgetting the game's actions", _actions.Reset);

                // "Mute callouts" lasts until the game stops, so that a mute forgotten does not silence the next session.
                _callouts.Muted = false;
            }

            AppShutdown.Guarded(log, "Recording the game's start or stop", () => Record(LedgerInput.Detection(_detection, GameVersion.Read)));
            if (_detection.IsRunning)
            {
                AppShutdown.Guarded(log, "Reading the store of places again", () => PlacesChanged(_places.Refresh()));
            }

            AppShutdown.Guarded(log, "Following Game.log", _gameLog.Update);
            AppShutdown.Guarded(log, "Following the telemetry", _run.Update);
            AppShutdown.Guarded(log, "Showing the state", () => _tray.SetTooltip(Tooltip()));
        };

        // Voice: the mute key and the commands are checked against the player's bindings, from the game's folder while
        // it runs and the defaults while it does not. What a clip said is carried out on the dispatcher; the unmatched
        // text is not understood until #142 hands it to the LLM. What the player hears goes through the speaker's one
        // queue, which a press silences.
        _speaker = new Speaker(
            voice.Output,
            voice.Voice,
            new ClipFiles(Path.Combine(folder, ClipFiles.FolderName)),
            clip => voice.Sound(clip.StartsWith("confirm_", StringComparison.Ordinal) ? SystemSound.Question : SystemSound.Warning),
            TimeProvider.System,
            log);
        _speaker.NotesChanged += PostTooltip;

        var bindings = new BindingStore(Install, DefaultActions.All, log);
        _keys = voice.Keys;
        _mute = new SettingsChatMute(voice.Keyboard, () => bindings.Current);
        _queue = new InputQueue(voice.Keyboard, () => bindings.Current, _actions, Task.Delay, _dispatcher.Post, (_, _) => { }, TimeProvider.System, log);
        _commands = new CommandRunner(
            new GameCommands(_queue, () => bindings.Current, () => _detection.IsRunning),
            Reply,
            PostUnlessStopped,
            TimeProvider.System,
            log,
            Ask,
            OwnPhrase);

        // An utterance no fixed phrase matched goes to the LLM, with the ledger's queries, the store of places' and the
        // game's actions as its tools, off the dispatcher; its answer goes through the speaker's queue, and the actions it chose, once checked,
        // through the command runner, as a matched utterance's commands do.
        // One hourly bound for the questions and the debriefs together (CLOUD-7).
        // One sender for both, so that a key refused or accepted by either shows on the tray.
        var budget = new ExchangeBudget(TimeProvider.System);
        _llm = new LlmSender(voice.Llm, voice.Keys, TimeProvider.System, log);
        _llm.KeyRefusedChanged += PostTooltip;
        var ledgerRecords = LedgerQueries.FromFile(Path.Combine(folder, LedgerFile.FileName));
        _answers = new Answers(
            _llm,
            new LedgerQueries(ledgerRecords, TimeZoneInfo.Local, TimeProvider.System, () => _trip.Now, StopNames.Through(() => _places.Index), () => _places.Index),
            new PlaceQueries(() => _places.Index, () => _places.Note == PlacesStatus.PatchNote, () => _trip.Now.Stop, () => _trip.Now.Jurisdiction),
            new ReadingQueries(_dispatcher.Post, () => new HydrogenNow(_ship, _pilot, _landed, _hydrogen.Now, _hydrogen.MinutesLeft(DateTimeOffset.UtcNow))),
            budget,
            _speaker.Say,
            (phrases, exchange) => PostUnlessStopped(() => _commands.Chosen(phrases, exchange)),
            TimeProvider.System,
            log);

        // Fuel for the trip: a quantum target set at a named stop, seated as the pilot, is checked against the fuel its
        // route usually takes in this ship (docs/voice.md "Fuel for the Trip"). The trip has followed the line already,
        // since its handler was added first.
        _gameLog.EventRead += line =>
        {
            if (line is QuantumTargetedLine { Destination: not null })
            {
                TripFuel(ledgerRecords);
            }
        };

        // The debriefs: the rules decide when one is due, the code works out its figures, and the LLM or the fallback
        // words them (docs/voice.md "The Debriefs").
        _debriefWaits = new DebriefWaits(TimeProvider.System, PostUnlessStopped, () => DebriefsWanted, log);
        _debriefs = new DebriefTriggers(
            ledgerRecords,
            new Debriefs(_llm, budget, _speaker.Say, TimeProvider.System, log),
            TimeZoneInfo.Local,
            log);
        _gameLog.EventRead += line =>
        {
            if (LedgerInput.Log(line) is SessionPhase { Phase: PhaseKind.Left or PhaseKind.Quit })
            {
                _debriefWaits.SessionEnded(() => GiveDebrief(debriefs => debriefs.SessionEndedAsync()));
            }
        };
        // An utterance carries the voice session it was recognised in, and a press ends the LLM's exchange in flight, so
        // that nothing reaches the game once the player has moved on (docs/voice.md "One Exchange").
        var recogniser = new Recogniser(
            voice.Speech,
            utterance =>
            {
                var session = _commands.Session;
                PostUnlessStopped(() => _commands.Heard(utterance, session));
            },
            TimeProvider.System,
            log);
        _pushToTalk = new PushToTalk(voice.Reader, voice.Microphone, _mute, recogniser, TimeProvider.System, log);
        _pushToTalk.StatusChanged += PostTooltip;
        _pushToTalk.Held += _speaker.Hold;
        _pushToTalk.Held += held =>
        {
            if (held)
            {
                PostUnlessStopped(_commands.Pressed);
            }
        };
        _pushToTalk.Dropped += Dropped;

        // The callouts' derived reading, hydrogen at this burn, from the layer's hydrogen (docs/voice.md "The Callouts").
        _readingSubscriptions.Add(layer.SubscribeReading(GameReadings.HydrogenFuel, Hydrogen));

        // A credit starts the 2 minutes after which a run's debrief may be due.
        _readingSubscriptions.Add(layer.SubscribeReading(GameReadings.Balance, Balance));

        _shutdown = new AppShutdown(
            _dispatcher,
            scheduler,
            _writer,
            log,
            stopReading:
            [
                // The ledger's sources first, then what voice must do at once: the command runner before push-to-talk,
                // so that a clip recognised meanwhile carries the session that ends, and push-to-talk lets the mute key
                // up, closes the capture and stops reading the buttons.
                new("the detection", _detection.Stop),
                new("Game.log", _gameLog.Stop),
                new("the telemetry", _connection.Stop),
                new("the command runner", _commands.SwitchedOff),
                new("push-to-talk", _pushToTalk.SwitchOff),
                new("the speaker", _speaker.Silence),
                new("the callouts", () => _calloutClock.Voice(on: false)),
                new("the debriefs", _debriefWaits.Cancel),
                new("the exchanges", _commands.Dispose),
                new("the input queue", _queue.Complete),
                new("the collection counts", _collections.Stop),
            ],
            readingStopped: () => _connection.Running,
            stopRecording: _recorder.Stop,
            releaseVoice: () => SpeakerThen("Stopping the speaker", _speaker.Stop),
            closeTray: _tray.Close);

        // The store of places is read again when its file changes, so that an update made while the app runs takes effect
        // (docs/locations.md "Knowing When to Update"), and compared with the build each new Game.log names.
        _placesWatcher = PlacesWatcher(folder);
        _gameLog.EventRead += line =>
        {
            if (line is BuildNamedLine build && _detection.Install?.Channel is { } channel)
            {
                PlacesChanged(_places.GameBuild(channel, build.Build));
            }
        };
    }

    /// <inheritdoc/>
    public bool StartsWithWindows => _startsWithWindows;

    /// <inheritdoc/>
    public bool VoiceIsOn => _pushToTalk.Status.IsOn;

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
            log.Info($"The callouts are {(settings.Callouts ? "on" : "off")} and the debriefs {(settings.Debriefs ? "on" : "off")}");
            ProcessSettings.KeepOutOfTheWay(log);

            var startup = new StartWithWindows(new RegistryRunKey(), Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Quartermaster.exe"), log);
            startup.Apply(settings.StartWithWindows);

            // The tray is built first and gets the app's commands when it runs, so that neither needs the other to
            // exist when it is built.
            var app = new BackgroundApp(
                log,
                settings,
                store,
                new WindowsGameProcess(log),
                startup,
                new TrayWindow(log),
                Launcher.ForThisProcess(),
                AppFolder.Path,
                new VoiceParts(
                    new RawInputButtons(log),
                    new WasapiMicrophone(),
                    new WindowsGameKeyboard(),
                    new WhisperLoader(AppContext.BaseDirectory, Path.Combine(AppFolder.Path, SpeechFiles.Model.Name)),
                    NativeMethods.Play,
                    new CredentialKeyStore(),
                    new WasapiSpeakers(),
                    new SherpaLoader(AppContext.BaseDirectory, Path.Combine(AppFolder.Path, SynthesisFiles.FolderName)),
                    new MessagesClient()));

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

        // The loops run before the ledger is read, so that a shutdown that begins meanwhile takes its steps. The input
        // queue's loop ends once the shutdown's first step completes it and the presses queued are sent, or is
        // cancelled at the deadline.
        _shutdown.StartLoops(_writer.WriteAsync, _queue.RunAsync);
        _collections.Start();

        var load = await LoadLedgerAsync();

        // One item, so that the recorder resumes before the detection starts, and neither runs once a shutdown has
        // begun: its first step is posted only after it yields, so this item can run before it.
        _dispatcher.Post(() =>
        {
            if (!_shutdown.HasBegun)
            {
                _recorder.Resume(load.Records);
                _detection.Start();
                if (_settings.Voice)
                {
                    SwitchVoiceOn();
                }
            }
        });

        if (!_shutdown.HasBegun)
        {
            try
            {
                await Task.Factory.StartNew(
                    () => _tray.Run(Tooltip(), this),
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
        await _shutdown.LoopsEnded;
        return exitCode;
    }

    /// <inheritdoc/>
    public void ToggleStartWithWindows() => PostUnlessStopped(ChangeStartWithWindows);

    /// <inheritdoc/>
    public void ToggleVoice() => PostUnlessStopped(ChangeVoice);

    /// <inheritdoc/>
    public bool CalloutsOn => _settings.Callouts;

    /// <inheritdoc/>
    public void ToggleCallouts() => PostUnlessStopped(() =>
    {
        if (_store.Update(settings => settings with { Callouts = !settings.Callouts }) is { } changed)
        {
            _settings = changed;
            _callouts.Enabled = changed.Callouts;
            _log.Info(changed.Callouts ? "The callouts were switched on" : "The callouts were switched off");
        }
        else
        {
            _log.Warning("The callouts' setting was not kept, since the settings can't be written");
        }
    });

    /// <inheritdoc/>
    public bool DebriefsOn => _settings.Debriefs;

    /// <inheritdoc/>
    public void ToggleDebriefs() => PostUnlessStopped(() =>
    {
        if (_store.Update(settings => settings with { Debriefs = !settings.Debriefs }) is { } changed)
        {
            _settings = changed;
            _log.Info(changed.Debriefs ? "The debriefs were switched on" : "The debriefs were switched off");
        }
        else
        {
            _log.Warning("The debriefs' setting was not kept, since the settings can't be written");
        }
    });

    /// <inheritdoc/>
    public void OpenButtonPicking() => PostUnlessStopped(() => _launcher.OpenCommand(ConsoleCommands.VoiceCommand.PickPrivate));

    /// <inheritdoc/>
    public void OpenSetup() => PostUnlessStopped(() => _launcher.OpenCommand(ConsoleCommands.SetupCommand.Name));

    /// <inheritdoc/>
    public bool PlacesNeedUpdate => _placesNeedUpdate;

    /// <inheritdoc/>
    public void OpenPlacesUpdate() => PostUnlessStopped(() =>
    {
        var install = _detection.Install ?? GameInstall.FromSetting(_settings.GameFolder);
        _launcher.OpenCommand(install is null
            ? ConsoleCommands.PlacesCommand.UpdateCommand
            : $"{ConsoleCommands.PlacesCommand.UpdateCommand} {ConsoleCommands.PlacesCommand.GameFolderName} \"{install.Folder}\"");
    });

    /// <inheritdoc/>
    public void OpenDataFolder() => PostUnlessStopped(() => _launcher.OpenFolder(_folder));

    /// <inheritdoc/>
    public void OpenReport() => PostUnlessStopped(() => _launcher.OpenCommand(Reports.ReportCommand.Name));

    /// <inheritdoc/>
    public void OpenLabelling() => PostUnlessStopped(() => _launcher.OpenCommand(Labelling.LabelCommand.Name));

    /// <summary>
    /// Posts an item the tray, a timer, the watcher or an utterance asks for, which does nothing once the shutdown's
    /// first step has run (docs/app.md "Shutting Down"), so that nothing is switched on or carried out during it.
    /// </summary>
    private void PostUnlessStopped(Action action) => _dispatcher.Post(() =>
    {
        if (!_shutdown.Stopped)
        {
            action();
        }
    });

    /// <inheritdoc/>
    public void Quit() => _ = ShutdownAsync();

    /// <inheritdoc/>
    public void EndSession() => ShutdownAsync().Wait(AppShutdown.EndSessionWait);

    /// <summary>
    /// Stops the app, whichever way it ended (docs/app.md "Shutting Down"); the steps run once, and a second
    /// call waits for the same ones.
    /// </summary>
    public Task ShutdownAsync() => _shutdown.ShutdownAsync();

    public void Dispose()
    {
        _placesWatcher?.Dispose();
        _pushToTalk.Dispose();
        _collections.Dispose();
        _debriefWaits.Dispose();
        _speaker.Dispose();
        _commands.Dispose();
        _actions.Dispose();
        _connection.Dispose();
        foreach (var subscription in _readingSubscriptions)
        {
            subscription.Dispose();
        }

        _shutdown.Dispose();
    }

    /// <summary>The informational version the build stamped, <c>0.2.0+&lt;sha&gt;</c>, read from a generated constant, not an attribute.</summary>
    private static string Version() => BuildVersion.Informational;

    /// <summary>
    /// Plays what the player hears for an utterance (docs/voice.md "What the Player Hears"): the tone for a command
    /// sent, and the reply's clip for the rest, through the speaker's queue, which stands a system sound in for a clip
    /// that is missing.
    /// </summary>
    private void Reply(Reply reply) =>
        _speaker.Say(reply.Kind == ReplyKind.Sent ? new ToneSaying() : new ClipSaying(reply.Clip));

    /// <summary>
    /// A press that came to nothing: "Too long." for a clip cut at 15 seconds, and "Can't mute the chat." for a refused
    /// mute (docs/voice.md "What the Player Hears"). The button is still held, so the speaker plays it at the release.
    /// </summary>
    private void Dropped(PressDropped why) =>
        _speaker.Say(new ClipSaying(why == PressDropped.TooLong ? "too_long" : "cant_mute"));

    /// <summary>
    /// One of the app's own phrases (docs/voice.md "The App's Own Phrases"): "mute callouts" silences the callouts until
    /// "callouts on" or the game's stop, held in memory only, and each plays its clip. The debriefs' phrases are #145's.
    /// </summary>
    private void OwnPhrase(WholePhraseKind kind)
    {
        switch (kind)
        {
            case WholePhraseKind.MuteCallouts:
                _callouts.Muted = true;
                _log.Info("The callouts were muted");
                _speaker.Say(new ClipSaying("callouts_muted"));
                break;
            case WholePhraseKind.CalloutsOn:
                _callouts.Muted = false;
                _log.Info("The callouts' mute ended");
                _speaker.Say(new ClipSaying("callouts_on"));
                break;
            case WholePhraseKind.Debrief:
                GiveDebrief(debriefs => debriefs.RequestedAsync(session: false));
                break;
            case WholePhraseKind.DebriefSession:
                GiveDebrief(debriefs => debriefs.RequestedAsync(session: true));
                break;
        }
    }


    /// <summary>Whether a debrief may be given unasked: voice on, the debriefs switched on and not muted.</summary>
    private bool DebriefsWanted => _pushToTalk.Status.IsOn && _settings.Debriefs && !_callouts.Muted;

    /// <summary>A new balance: a rise is a credit, which starts the 2 minutes again.</summary>
    private void Balance(ReadingValue? value)
    {
        if (value is null)
        {
            return;
        }

        var credit = _balance is { } before && value.Number > before;
        _balance = value.Number;
        if (credit)
        {
            _debriefWaits.Credit(() => GiveDebrief(debriefs => debriefs.RunClosedAsync()));
        }
    }

    /// <summary>Gives a debrief off the dispatcher; a failure is logged by its type.</summary>
    private void GiveDebrief(Func<DebriefTriggers, Task> give) => _ = Task.Run(async () =>
    {
        try
        {
            await give(_debriefs);
        }
        catch (Exception e)
        {
            _log.Error("A debrief failed", e);
        }
    });

    /// <summary>A new value of the hydrogen, into its derived reading and on to the callouts' rules.</summary>
    private void Hydrogen(ReadingValue? value)
    {
        var now = value?.Time ?? DateTimeOffset.UtcNow;
        if (value is null)
        {
            _hydrogen.Reset();
        }
        else if (_hydrogen.Take(value.Number, value.Time))
        {
            Callout(new Refilled(now));
        }

        Callout(new HydrogenMinutes(now, _hydrogen.MinutesLeft(now)));
    }

    /// <summary>One input to the recorder, which the current trip follows too, so that both see the same game.</summary>
    private void Record(GameEvent input)
    {
        _recorder.Take(input);
        _trip.Take(input);
    }

    /// <summary>
    /// A telemetry frame's facts: where the player sits and whether the ship has landed. A change of ship, leaving the
    /// pilot's seat or a landing starts the hydrogen's measuring again, so that a rate from another moment is never
    /// used. A frame reaches here only when its facts changed, so <see cref="CalloutClock"/> lets time pass for the
    /// rules between them.
    /// </summary>
    private void Frame(FrameFacts facts, DateTimeOffset time)
    {
        var pilot = facts.Seat == Seats.Seated && facts.Role == CrewRoles.Pilot;
        var landed = facts.Landed ?? false;
        if (facts.Ship != _ship || (_pilot && !pilot) || (landed && !_landed))
        {
            _hydrogen.Reset();
        }

        (_ship, _pilot, _landed) = (facts.Ship, pilot, landed);
        Callout(new FlightState(time, pilot, landed, InUniverse: true));
        Callout(new HydrogenMinutes(time, _hydrogen.MinutesLeft(time)));
    }

    /// <summary>The stream went down: the ship is no longer known, so no callout plays and the measuring starts again.</summary>
    private void StreamDown()
    {
        _calloutClock.Stream(up: false);
        _hydrogen.Reset();
        (_ship, _pilot, _landed) = (null, false, false);
        Callout(new FlightState(DateTimeOffset.UtcNow, Pilot: false, Landed: false, InUniverse: false));
    }

    /// <summary>Feeds the callouts' rules while voice is on, and queues each callout due, checked again before it plays.</summary>
    private void Callout(CalloutInput input)
    {
        if (!_pushToTalk.Status.IsOn)
        {
            return;
        }

        foreach (var clip in _callouts.Take(input))
        {
            _log.Info($"The callout {clip} is due");
            _speaker.Say(new ClipSaying(clip, SpeechPriority.Callout, () => _callouts.StillDue(clip)));
        }
    }

    /// <summary>
    /// Works out the fuel the trip to the target set now usually takes, off the dispatcher, from the ledger's records and
    /// what the game shows now (<see cref="CurrentTrip"/>), and hands each kind with a median and a reading now to the
    /// callouts' rules on the dispatcher. Nothing is done while voice is off, or unless the player sits as the pilot at a
    /// named stop.
    /// </summary>
    /// <summary>
    /// For each kind of fuel with a reading now and three legs or more of the route in this ship, what the tank would
    /// hold after the median leg and after the one that used the most (<see cref="LedgerLegs.Usual"/>).
    /// </summary>
    internal static List<TripKind> TripKinds(IReadOnlyList<LedgerRecord> records, string ship, string stop, string target, TripNow now, Func<string, string>? stopKey = null) =>
        [.. (LedgerLegs.Usual(records, ship, stop, target, now.Hydrogen, now.Quantum, stopKey) ?? [])
            .Where(u => u.LeftAfterMedian is not null && u.LeftAfterMost is not null)
            .Select(u => new TripKind(u.Kind, u.LeftAfterMedian!.Value, u.LeftAfterMost!.Value))];

    private void TripFuel(Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> records)
    {
        var now = _trip.Now;
        if (!_pushToTalk.Status.IsOn || !now.Pilot || now.Ship is not { } ship || now.Stop is not { } stop || now.Target is not { } target)
        {
            return;
        }

        var time = DateTimeOffset.UtcNow;
        _ = Task.Run(async () =>
        {
            try
            {
                var kinds = TripKinds(await records(CancellationToken.None), ship, stop, target, now, StopNames.KeysThrough(() => _places.Index));
                if (kinds.Count > 0)
                {
                    PostUnlessStopped(() => Callout(new TripFuel(time, target, kinds)));
                }
            }
            catch (Exception e)
            {
                _log.Error("The fuel for the trip could not be worked out", e);
            }
        });
    }
    /// <summary>
    /// Hands an utterance no fixed phrase matched to the LLM, off the dispatcher, with the token the command runner ends
    /// its exchange by; a failure is logged by its type. Its end is posted back, so that "cancel" knows none is in flight,
    /// and it runs even when the token is cancelled first, so that its end is posted all the same.
    /// </summary>
    private void Ask(Unmatched utterance, CancellationToken exchange) => _ = Task.Run(async () =>
    {
        try
        {
            await (utterance.ReleasedAt is { } releasedAt
                ? _answers.AskAsync(utterance.Text, releasedAt, exchange)
                : _answers.AskAsync(utterance.Text, exchange));
        }
        catch (Exception e)
        {
            _log.Error("An exchange failed", e);
        }
        finally
        {
            PostUnlessStopped(() => _commands.ExchangeDone(exchange));
        }
    }, CancellationToken.None);

    /// <summary>
    /// Works the tooltip out on the dispatcher, for a change raised on another thread, so that the state it reads stays
    /// on the dispatcher and the tooltips reach the tray in the order of the changes (docs/app.md "The Tray Icon").
    /// </summary>
    private void PostTooltip() => _dispatcher.Post(() => _tray.SetTooltip(Tooltip()));

    /// <summary>
    /// The tooltip: the app's state, and voice's on a second line (docs/voice.md "The App's States"), with its notes
    /// while voice is on: answers off without the LLM's key, since voice works without it ("Offline"), clips missing,
    /// and no speaking voice.
    /// </summary>
    private string Tooltip()
    {
        var voice = _pushToTalk.Status;
        var line = voice.Text;
        if (voice is VoiceOn)
        {
            if (!_answerKeySet)
            {
                line += ", answers off: no Anthropic key";
            }
            else if (_llm.KeyRefused)
            {
                line += ", answers off: the Anthropic key was refused";
            }

            if (_speaker.ClipsMissing)
            {
                line += ", clips missing";
            }

            if (_speaker.VoiceMissing)
            {
                line += ", no speaking voice";
            }
        }

        return _places.Note is { } places ? $"{Status().Tooltip}\n{line}\n{places}" : $"{Status().Tooltip}\n{line}";
    }

    /// <summary>
    /// Whether the LLM's key is set, checked without keeping it. A store Windows refuses counts as no key, and is
    /// logged by its error code alone.
    /// </summary>
    private bool AnswerKeySet()
    {
        try
        {
            if (_keys.Has(ApiKeys.Anthropic))
            {
                return true;
            }

            _log.Info("Answers are off, since no Anthropic key is set");
            return false;
        }
        catch (KeyStoreException e)
        {
            _log.Warning($"Answers are off, since the keys can't be read: {e.Message}");
            return false;
        }
    }

    /// <summary>
    /// Switches voice on, reading the settings again so that a button picked meanwhile takes effect (docs/voice.md
    /// "Switching Voice On and Off"). A file that can't be read for now leaves the settings the app holds as they are.
    /// False when it was left off, as with no button picked.
    /// </summary>
    private bool SwitchVoiceOn()
    {
        _settings = _store.Read() ?? _settings;
        _mute.Use(_settings.MuteKey);
        _answerKeySet = AnswerKeySet();
        var on = _pushToTalk.SwitchOn(_settings.Buttons);
        if (on)
        {
            _commands.SwitchedOn();
            _callouts.Enabled = _settings.Callouts;
            _callouts.Muted = false;
            _calloutClock.Voice(on: true);
            StartSpeaker();
            PlacesChanged(_places.Load(PlacesChannel()));
        }

        _tray.SetTooltip(Tooltip());
        return on;
    }

    /// <summary>
    /// Starts the speaker: at once when no stop is still under way, as at the app's start, so that its notes are known
    /// with voice's state; else after that stop, off the dispatcher, so that the two never overlap.
    /// </summary>
    private void StartSpeaker()
    {
        lock (_speakerGate)
        {
            if (_speakerWork.IsCompleted)
            {
                _speaker.Start();
                return;
            }
        }

        SpeakerThen("Starting the speaker", _speaker.Start);
    }

    /// <summary>
    /// Runs a start or a stop of the speaker after the last one, off the dispatcher, so that a switch-off never holds the
    /// dispatcher while the speaker's thread ends or the voice's load is waited for (docs/app.md "Shutting Down"). A
    /// failure is logged by its type. Returns when this one is done.
    /// </summary>
    private Task SpeakerThen(string what, Action action)
    {
        lock (_speakerGate)
        {
            return _speakerWork = _speakerWork.ContinueWith(
                _ => AppShutdown.Guarded(_log, what, action),
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default);
        }
    }

    /// <summary>
    /// Turns voice over from the tray. The setting is written only when voice switched as asked, so that voice left
    /// off for want of a button stays off at the next start too. A setting that can't be written is logged.
    /// </summary>
    private void ChangeVoice()
    {
        var wanted = !_pushToTalk.Status.IsOn;
        if (wanted)
        {
            if (!SwitchVoiceOn())
            {
                return;
            }
        }
        else
        {
            // The command runner first, so that a clip recognised during the switch-off carries the session that ends.
            _commands.SwitchedOff();
            _pushToTalk.SwitchOff();
            _calloutClock.Voice(on: false);
            _debriefWaits.Cancel();
            SpeakerThen("Stopping the speaker", _speaker.Stop);
            PlacesChanged(_places.Clear());
        }

        if (_store.Update(settings => settings with { Voice = wanted }) is { } changed)
        {
            _settings = changed;
        }
        else
        {
            _log.Warning("The voice setting was not kept, since the settings can't be written");
        }
    }

    /// <summary>
    /// The channel whose store of places voice reads: the running game's, else the setting's folder's, else LIVE.
    /// </summary>
    private string PlacesChannel() =>
        _detection.Install?.Channel ?? GameInstall.FromSetting(_settings.GameFolder)?.Channel ?? "LIVE";

    /// <summary>After a change to the store of places or the game's build: the menu's flag, and the tooltip when the note changed.</summary>
    private void PlacesChanged(bool noteChanged)
    {
        _placesNeedUpdate = _places.NeedsUpdate;
        if (noteChanged)
        {
            _tray.SetTooltip(Tooltip());
        }
    }

    /// <summary>
    /// Watches the stores' folder, posting a check of the store to the dispatcher at each change; null when the folder
    /// can't be watched, and then the store is read again only at each game start and each switch-on.
    /// </summary>
    private FileSystemWatcher? PlacesWatcher(string folder)
    {
        try
        {
            var places = Directory.CreateDirectory(Path.Combine(folder, PlaceStoreFile.FolderName)).FullName;
            var watcher = new FileSystemWatcher(places, "*.json") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName };
            FileSystemEventHandler changed = (_, _) => PostUnlessStopped(() => PlacesChanged(_places.Refresh()));
            watcher.Changed += changed;
            watcher.Created += changed;
            watcher.Deleted += changed;
            watcher.Renamed += (_, _) => PostUnlessStopped(() => PlacesChanged(_places.Refresh()));
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _log.Warning($"The store of places' folder can't be watched: {e.GetType().Name}");
            return null;
        }
    }

    private AppStatus Status() =>
        _writer.IsFailing ? new LedgerProblem() :
        _detection.IsRunning ? new Recording(_detection.Install?.Channel) : new Idle();

    /// <summary>
    /// Turns "Start with Windows" over (docs/app.md "The Tray Icon"). The Run key is written first, and the setting
    /// and the check mark change only once both it and the settings' file are written; a file that can't be written
    /// puts the Run key back, so that the two never disagree. A failure is logged without the path or the key's
    /// value, since the tray has no way to say it.
    /// </summary>
    private void ChangeStartWithWindows()
    {
        var wanted = !_settings.StartWithWindows;
        if (!_startup.Apply(wanted))
        {
            _log.Warning("Start with Windows was left as it was, since the Run key can't be changed");
            return;
        }

        if (_store.Update(settings => settings with { StartWithWindows = wanted }) is not { } changed)
        {
            _startup.Apply(!wanted);
            _log.Warning("Start with Windows was left as it was, since the settings can't be written");
            return;
        }

        _settings = changed;
        _startsWithWindows = wanted;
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
}
