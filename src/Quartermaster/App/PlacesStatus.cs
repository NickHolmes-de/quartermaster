using Quartermaster.Logging;
using Quartermaster.Places;

namespace Quartermaster.App;

/// <summary>
/// The background app's store of places for the game's channel, and whether it needs updating (docs/locations.md
/// "Knowing When to Update"): loaded when voice is switched on, again when its file changes, and compared with the
/// build <c>Game.log</c> names at each game start. A store of another format counts as no store. The log says which
/// builds differ, and names no place. Called on the dispatcher only.
/// </summary>
internal sealed class PlacesStatus(string appFolder, AppLog log)
{
    /// <summary>The note while there is no store.</summary>
    public const string NotBuiltNote = "Places: not built yet";

    /// <summary>The note while the store is from another build of the game.</summary>
    public const string PatchNote = "Places: update after the patch";

    /// <summary>The note while the store can't be read, as one of an older format after an update of the app.</summary>
    public const string UpdateNeededNote = "Places: update needed";

    private DateTime? _loadedWrite;
    private string? _refused;
    private string? _gameBuild;
    private string? _gameBuildChannel;
    private string? _logged;

    /// <summary>The channel whose store is loaded, or null while none is wanted, as while voice is off.</summary>
    public string? Channel { get; private set; }

    /// <summary>The store's queries, or null while there is no store.</summary>
    public PlaceIndex? Index { get; private set; }

    /// <summary>
    /// The tray's note: null while the store matches, or no channel is wanted, or the game's build is not known yet
    /// and there is a store.
    /// </summary>
    public string? Note => Channel is null ? null
        : Index is null ? (_refused is null ? NotBuiltNote : UpdateNeededNote)
        : Mismatched ? PatchNote
        : null;

    /// <summary>Whether the menu offers "Update places".</summary>
    public bool NeedsUpdate => Note is not null;

    private bool Mismatched => Index is { } index && _gameBuild is { } build && _gameBuildChannel == Channel && build != index.Store.Build;

    /// <summary>Loads <paramref name="channel"/>'s store, as when voice is switched on, and says whether the note changed.</summary>
    public bool Load(string channel)
    {
        var before = Note;
        Channel = channel;
        Read();
        Report();
        return Note != before;
    }

    /// <summary>Forgets the store, as when voice is switched off, so that no note shows.</summary>
    public bool Clear()
    {
        var before = Note;
        (Channel, Index, _loadedWrite, _logged, _refused) = (null, null, null, null, null);
        return Note != before;
    }

    /// <summary>
    /// Reads the store again when its file's last-write time changed since it was read, so that an update made while
    /// the app runs takes effect, and says whether the note changed.
    /// </summary>
    public bool Refresh()
    {
        if (Channel is null || LastWrite() == _loadedWrite)
        {
            return false;
        }

        var before = Note;
        Read();
        Report();
        return Note != before;
    }

    /// <summary>
    /// The game started, and <c>Game.log</c> named <paramref name="build"/> for <paramref name="channel"/>; the store
    /// is compared with it. A game of another channel loads that channel's store, when one is wanted. Says whether the
    /// note changed.
    /// </summary>
    public bool GameBuild(string channel, string? build)
    {
        var before = Note;
        (_gameBuild, _gameBuildChannel) = (build, channel);
        if (Channel is not null && Channel != channel)
        {
            Channel = channel;
            Read();
        }

        Report();
        return Note != before;
    }

    private string Path => PlaceStoreFile.PathFor(appFolder, Channel!);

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

    private void Read()
    {
        _loadedWrite = LastWrite();
        _refused = null;
        if (_loadedWrite is null)
        {
            Index = null;
            return;
        }

        try
        {
            Index = new PlaceIndex(PlaceStoreFile.Read(Path));
        }
        catch (InvalidDataException e)
        {
            // An older format, or not a store: the message names the formats or the line, and no place.
            _refused = e.Message;
            Index = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Warning($"The store of places for {Channel} can't be read: {e.GetType().Name}");
            Index = null;
        }
    }

    /// <summary>Logs the note's reason once each time it changes: the two builds, or that there is no store.</summary>
    private void Report()
    {
        var reason = Note switch
        {
            NotBuiltNote => $"There is no store of places for {Channel}",
            UpdateNeededNote => $"The store of places for {Channel} is refused: {_refused}",
            PatchNote => $"The store of places for {Channel} is from build {Index!.Store.Build}, and the game is build {_gameBuild}",
            _ => null,
        };
        if (reason is not null && reason != _logged)
        {
            log.Info(reason);
        }

        _logged = reason;
    }
}
