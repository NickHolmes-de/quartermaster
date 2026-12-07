using System.Buffers;
using Mags.Game;
using Mags.Logging;
using Mags.Protocol;

namespace Mags.App;

/// <summary>
/// Checks a game's folder the app takes from the settings, whether the settings window or the file set it (GAME-21,
/// docs/game.md "The Folder and the Channel"): an absolute path on a drive Windows reports as fixed or removable, never
/// a network drive, a UNC path or a device path, both as given and as Windows resolves it through every link and
/// junction, and a channel's folder. A link on a local drive can point to another host, so the path as given is not
/// enough. Each link is followed one hop at a time from what it holds, never by opening its target, so that a host is
/// not reached before it is refused. It reads the disk and caches nothing; the background app holds its result until
/// the settings change or a window is sent them.
/// </summary>
/// <param name="linkTarget">
/// The target a file or folder that is a link holds, one hop, absolute; null when it is none; throws when it can't be read.
/// </param>
/// <param name="driveType">The type of the drive whose root is given, as <c>C:\</c>.</param>
internal sealed class GameFolderCheck(Func<string, string?> linkTarget, Func<string, DriveType> driveType)
{
    /// <summary>The most links followed in one path, so that a loop of links ends.</summary>
    public const int MaxLinks = 40;

    private static readonly SearchValues<char> InvalidNameChars = SearchValues.Create(Path.GetInvalidFileNameChars());

    /// <summary>The check over the disk.</summary>
    public static GameFolderCheck OnDisk { get; } = new(LinkTargetOnDisk, root => new DriveInfo(root).DriveType);

    /// <summary>Why <paramref name="folder"/> is not used; null when it is.</summary>
    public GameFolderProblem? Problem(string folder)
    {
        if (!OnThisPc(folder.Trim()))
        {
            return GameFolderProblem.NotOnThisPc;
        }

        return GameInstall.FromSetting(folder) is null ? GameFolderProblem.NoChannelFolder : null;
    }

    /// <summary>The folder's install when <paramref name="folder"/> is set and passes the check; else null.</summary>
    public GameInstall? Install(string? folder) =>
        !string.IsNullOrWhiteSpace(folder) && Problem(folder) is null ? GameInstall.FromSetting(folder) : null;

    /// <summary>
    /// The folder's install as <see cref="Install(string?)"/> gives it, logging why a folder set is not used, without
    /// its path, so that a command's player is told.
    /// </summary>
    public GameInstall? Install(string? folder, AppLog log)
    {
        ArgumentNullException.ThrowIfNull(log);
        if (string.IsNullOrWhiteSpace(folder))
        {
            return null;
        }

        if (Problem(folder) is { } problem)
        {
            log.Warning($"The game's folder in the settings is not used, since {problem.Sentence}");
            return null;
        }

        return GameInstall.FromSetting(folder);
    }

    /// <summary>
    /// Whether <paramref name="path"/> is on a local drive as given and as resolved: each part of it in turn, and
    /// each link's target in its place, followed to its end, until the whole path is resolved.
    /// </summary>
    private bool OnThisPc(string path)
    {
        if (!Local(path))
        {
            return false;
        }

        try
        {
            var resolved = Path.GetFullPath(path);
            var links = 0;
            var root = Path.GetPathRoot(resolved)!;
            var parts = new Queue<string>(resolved[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries));
            var current = root;
            while (parts.TryDequeue(out var part))
            {
                // A part no file name may hold, as a quote, is no folder of this PC, and could break out of a command
                // line the folder is joined into.
                if (part.AsSpan().IndexOfAny(InvalidNameChars) >= 0)
                {
                    return false;
                }

                current = Path.Combine(current, part);
                if (linkTarget(current) is not { } target)
                {
                    continue;
                }

                if (++links > MaxLinks || !Local(target))
                {
                    return false;
                }

                // The target takes the link's place: its own parts are checked in turn, then the rest of the path, so
                // that a target that is a link itself is followed in turn.
                var full = Path.GetFullPath(target);
                var targetRoot = Path.GetPathRoot(full)!;
                parts = new Queue<string>(full[targetRoot.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).Concat(parts));
                current = targetRoot;
            }

            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether <paramref name="path"/> is absolute, on a drive letter, and on a fixed or removable drive: never a UNC
    /// path or a device path, which both begin with two separators.
    /// </summary>
    private bool Local(string path)
    {
        if (!Path.IsPathFullyQualified(path)
            || path.Length < 3
            || !char.IsAsciiLetter(path[0])
            || path[1] != Path.VolumeSeparatorChar
            || (path[2] != Path.DirectorySeparatorChar && path[2] != Path.AltDirectorySeparatorChar))
        {
            return false;
        }

        try
        {
            return driveType(path[..3]) is DriveType.Fixed or DriveType.Removable;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// The target a link on disk holds, one hop and never opened, so that a target on another host is not reached
    /// before it is refused: made absolute against the link's folder when relative, and without the <c>\\?\</c> prefix
    /// before a drive letter. Null for a path that is no link or does not exist.
    /// </summary>
    private static string? LinkTargetOnDisk(string path)
    {
        FileSystemInfo info = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
        return info.LinkTarget is { } target ? Absolute(target, path) : null;
    }

    /// <summary>
    /// <paramref name="target"/> as a path the check reads: a <c>\\?\</c> or <c>\??\</c> prefix before a drive letter
    /// taken off, since it names the same local path, and a relative target made absolute against
    /// <paramref name="link"/>'s folder. Any other prefixed path, as <c>\\?\UNC\</c> or a volume's, is left, and refused.
    /// </summary>
    internal static string Absolute(string target, string link)
    {
        foreach (var prefix in (ReadOnlySpan<string>)[@"\\?\", @"\??\"])
        {
            if (target.StartsWith(prefix, StringComparison.Ordinal)
                && target.Length >= prefix.Length + 3
                && char.IsAsciiLetter(target[prefix.Length])
                && target[prefix.Length + 1] == Path.VolumeSeparatorChar)
            {
                return target[prefix.Length..];
            }
        }

        return Path.IsPathRooted(target) || Path.GetDirectoryName(link) is not { } folder ? target : Path.GetFullPath(Path.Combine(folder, target));
    }
}

/// <summary>A <see cref="GameFolderProblem"/>'s words for the log, naming no path.</summary>
internal static class GameFolderProblemSentences
{
    extension(GameFolderProblem problem)
    {
        /// <summary>Why the folder is not used, to follow "since".</summary>
        public string Sentence => problem switch
        {
            GameFolderProblem.NotOnThisPc => "it is not on a drive of this PC",
            GameFolderProblem.NoChannelFolder => "it is no channel's folder",
            _ => problem.ToString(),
        };
    }
}
