using Quartermaster.Logging;
using Quartermaster.Places;

namespace Quartermaster.App;

/// <summary>No store is wanted yet, as before the app's start has loaded one.</summary>
internal sealed record NotWanted;

/// <summary>The channel has no store yet.</summary>
internal sealed record NotBuilt;

/// <summary>The store can't be taken, as one of an older format after an update of the app, for <paramref name="Why"/>, which names no place.</summary>
internal sealed record Refused(string Why);

/// <summary>The store is of <paramref name="StoreBuild"/>, and the game's <c>Game.log</c> named <paramref name="GameBuild"/>.</summary>
internal sealed record Stale(string StoreBuild, string GameBuild);

/// <summary>The store matches the game's build, or the build is not known yet.</summary>
internal sealed record Matches;

/// <summary>
/// The store's state (docs/locations.md "Knowing When to Update"), a case of its own for each, so that the tray's
/// note and the log's reason are exhaustive switches.
/// </summary>
internal union PlacesState(NotWanted, NotBuilt, Refused, Stale, Matches)
{
    /// <summary>The tray's note: null while the store matches or none is wanted.</summary>
    public string? Note => this switch
    {
        NotWanted or Matches => null,
        NotBuilt => PlacesStatus.NotBuiltNote,
        Refused => PlacesStatus.UpdateNeededNote,
        Stale => PlacesStatus.PatchNote,
    };
}

/// <summary>
/// The background app's store of places for the game's channel, and whether it needs updating (docs/locations.md
/// "Knowing When to Update"): loaded as the app starts, for the channel of the game's folder, again when its file
/// changes, and compared with the build <c>Game.log</c> names at each game start. A store of another format counts as
/// no store. The log says which builds differ, and names no place. Changed on the dispatcher only;
/// <see cref="Channel"/>, <see cref="Index"/>, <see cref="Note"/> and <see cref="NeedsUpdate"/> are read from one
/// immutable snapshot, published after each change, so that the LLM's tools and the tray's menu, off the dispatcher,
/// see a whole state.
/// </summary>
internal sealed class PlacesStatus(string appFolder, AppLog log)
{
    /// <summary>The note while there is no store.</summary>
    public const string NotBuiltNote = "Places: not built yet";

    /// <summary>The note while the store is from another build of the game.</summary>
    public const string PatchNote = "Places: update after the patch";

    /// <summary>The note while the store can't be read, as one of an older format after an update of the app.</summary>
    public const string UpdateNeededNote = "Places: update needed";

    // On the dispatcher only.
    private string? _channel;
    private PlaceIndex? _index;
    private DateTime? _loadedWrite;
    private string? _refused;
    private string? _gameBuild;
    private string? _gameBuildChannel;
    private string? _logged;

    // What the readers see, replaced whole after each change.
    private volatile Snapshot _snapshot = new(null, null, new NotWanted());

    /// <summary>The channel whose store is loaded, or null before the app's start has loaded one; any thread.</summary>
    public string? Channel => _snapshot.Channel;

    /// <summary>The store's queries, or null while there is no store; any thread.</summary>
    public PlaceIndex? Index => _snapshot.Index;

    /// <summary>
    /// The tray's note: null while the store matches, or no channel is wanted, or the game's build is not known yet
    /// and there is a store; any thread.
    /// </summary>
    public string? Note => _snapshot.State.Note;

    /// <summary>Whether the menu offers "Update places"; any thread.</summary>
    public bool NeedsUpdate => Note is not null;

    /// <summary>
    /// Whether the charts may be out of date: the store's build is another than the one <c>Game.log</c> named, as the
    /// tray's note says. False with no store, or no build known yet, as the tray shows no such note then; any thread.
    /// </summary>
    public bool ChartsDated => _snapshot.State is Stale;

    /// <summary>Loads <paramref name="channel"/>'s store, as the app starts, and says whether the note changed.</summary>
    public bool Load(string channel)
    {
        var before = Note;
        _channel = channel;
        Read();
        return Publish(before);
    }

    /// <summary>
    /// Watches the stores' folder, so that an update made while the app runs takes effect: <paramref name="changed"/> is
    /// called, on the watcher's thread, at each change, so that it posts <see cref="Refresh"/> to the dispatcher. Null when the
    /// folder can't be watched, and then the store is read again only at each game start.
    /// </summary>
    public FileSystemWatcher? Watch(Action changed)
    {
        try
        {
            var places = Directory.CreateDirectory(System.IO.Path.Combine(appFolder, PlaceStoreFile.FolderName)).FullName;
            var watcher = new FileSystemWatcher(places, "*.json") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName };
            watcher.Changed += (_, _) => changed();
            watcher.Created += (_, _) => changed();
            watcher.Deleted += (_, _) => changed();
            watcher.Renamed += (_, _) => changed();
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            log.Warning($"The store of places' folder can't be watched: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>
    /// Reads the store again when its file's last-write time changed since it was last read whole, or when the last
    /// read failed, so that an update made while the app runs takes effect, and a read a passing lock failed is made
    /// again; says whether the note changed.
    /// </summary>
    public bool Refresh()
    {
        if (_channel is null || LastWrite() == _loadedWrite)
        {
            return false;
        }

        var before = Note;
        Read();
        return Publish(before);
    }

    /// <summary>
    /// The game started, and <c>Game.log</c> named <paramref name="build"/> for <paramref name="channel"/>; the store
    /// is compared with it. A game of another channel loads that channel's store, once the start has loaded one. Says
    /// whether the note changed.
    /// </summary>
    public bool GameBuild(string channel, string? build)
    {
        var before = Note;
        (_gameBuild, _gameBuildChannel) = (build, channel);
        if (_channel is not null && _channel != channel)
        {
            _channel = channel;
            Read();
        }

        return Publish(before);
    }

    /// <summary>The state on the dispatcher.</summary>
    private PlacesState CurrentState
    {
        get
        {
            if (_channel is null)
            {
                return new NotWanted();
            }

            if (_index is not { } index)
            {
                return _refused is { } why ? new Refused(why) : new NotBuilt();
            }

            return _gameBuildChannel == _channel && _gameBuild is { } build && PlaceStoreFile.Stale(index.Store, build)
                ? new Stale(index.Store.Build, build)
                : new Matches();
        }
    }

    /// <summary>Publishes the state as one snapshot, logs the note's reason, and says whether the note changed.</summary>
    private bool Publish(string? before, bool report = true)
    {
        var state = CurrentState;
        _snapshot = new Snapshot(_channel, _index, state);
        if (report)
        {
            Report(state);
        }

        return state.Note != before;
    }

    private string Path => PlaceStoreFile.PathFor(appFolder, _channel!);

    private DateTime? LastWrite()
    {
        try
        {
            return File.Exists(Path) ? File.GetLastWriteTimeUtc(Path) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads the store. The file's time is kept only once the read gave an answer, a store or a refusal, so that one a
    /// passing lock kept from being read is read again at the next <see cref="Refresh"/>.
    /// </summary>
    private void Read()
    {
        var write = LastWrite();
        _loadedWrite = null;
        _refused = null;
        _index = null;
        if (write is null)
        {
            _loadedWrite = write;
            return;
        }

        try
        {
            _index = new PlaceIndex(PlaceStoreFile.Read(Path));
            _loadedWrite = write;
        }
        catch (InvalidDataException e)
        {
            // An older format, or not a store: the message names the formats or the line, and no place.
            _refused = e.Message;
            _loadedWrite = write;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Warning($"The store of places for {_channel} can't be read: {e.GetType().Name}");
        }
        catch (Exception e)
        {
            // A store the index can't take, as one with a part missing: refused, named by the exception's type alone.
            _refused = $"A store of places that can't be indexed: {e.GetType().Name}";
            _loadedWrite = write;
        }
    }

    /// <summary>Logs the note's reason once each time it changes: the two builds, or that there is no store.</summary>
    private void Report(PlacesState state)
    {
        var reason = state switch
        {
            NotBuilt => $"There is no store of places for {_channel}",
            Refused refused => $"The store of places for {_channel} is refused: {refused.Why}",
            Stale stale => $"The store of places for {_channel} is from build {stale.StoreBuild}, and the game is build {stale.GameBuild}",
            NotWanted or Matches => null,
        };
        if (reason is not null && reason != _logged)
        {
            log.Info(reason);
        }

        _logged = reason;
    }

    private sealed record Snapshot(string? Channel, PlaceIndex? Index, PlacesState State);
}
