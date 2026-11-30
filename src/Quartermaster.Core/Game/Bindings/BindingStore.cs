using System.Xml;
using Quartermaster.Logging;

namespace Quartermaster.Game.Bindings;

/// <summary>
/// The player's bindings, read when first needed and read again when <c>actionmaps.xml</c>'s last-write time
/// or the channel's folder has changed, checked at each use, so that a rebinding in game takes effect and
/// nothing watches the file (docs/bindings.md "Reading Again"). It may be used from any thread.
/// </summary>
public sealed class BindingStore
{
    private readonly Func<GameInstall?> _install;
    private readonly IReadOnlyList<DefaultAction> _defaults;
    private readonly AppLog _log;
    private readonly Lock _lock = new();

    private ActionBindings? _current;

    /// <summary>The file last read, null for none; with its last-write time, <see cref="DateTime.MinValue"/> when it was absent.</summary>
    private (string? Path, DateTime LastWrite)? _read;

    /// <param name="install">The game's folder, read at each use: <see cref="GameDetection.Install"/>.</param>
    /// <param name="defaults">The table of defaults: <see cref="DefaultActions.All"/>.</param>
    public BindingStore(Func<GameInstall?> install, IReadOnlyList<DefaultAction> defaults, AppLog log)
    {
        _install = install;
        _defaults = defaults;
        _log = log;
    }

    /// <summary>
    /// The bindings as the player's file has them now: the defaults alone while no folder is known or the
    /// channel has no file. A file that can't be read keeps the bindings read before, and is tried again at
    /// the next use.
    /// </summary>
    public ActionBindings Current
    {
        get
        {
            lock (_lock)
            {
                var install = _install();
                var path = install is null ? null : ActionMapsFile.PathIn(install);
                var file = path is null ? null : new FileInfo(path);
                (string? Path, DateTime LastWrite) state = (path, file is { Exists: true } ? file.LastWriteTimeUtc : DateTime.MinValue);
                if (_current is not null && _read == state)
                {
                    return _current;
                }

                try
                {
                    var rebinds = state.LastWrite == DateTime.MinValue ? new Dictionary<ActionId, PlayerRebind>() : ReadFile(path!);
                    _current = ActionBindings.Merge(_defaults, rebinds, _log);
                    _read = state;
                    _log.Debug(path is null
                        ? "Read the default bindings: no game folder is known"
                        : $"Read the bindings: {rebinds.Count} keyboard bindings of the player's in {install!.Channel}");
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException)
                {
                    _log.Warning($"The player's bindings can't be read, so the ones read before are kept: {AppLog.Describe(e)}");
                    _current ??= ActionBindings.Merge(_defaults, new Dictionary<ActionId, PlayerRebind>(), _log);
                }

                return _current;
            }
        }
    }

    private static Dictionary<ActionId, PlayerRebind> ReadFile(string path)
    {
        // Shared with the game, which may write it while the app reads.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return ActionMapsFile.Read(stream);
    }
}
