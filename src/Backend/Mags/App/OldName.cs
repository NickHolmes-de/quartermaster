using Mags.Logging;
using Mags.Voice.Keys;
using Mags.Voice.Native;

namespace Mags.App;

/// <summary>A line about a move from the old name, for the app's log or a command's console, with no path in it.</summary>
/// <param name="IsWarning">Whether something stayed under the old name.</param>
internal readonly record struct MoveNote(bool IsWarning, string Text);

/// <summary>
/// Moves what a build before the app was renamed kept under the name <c>Quartermaster</c>: the app's folder
/// (docs/app-files.md "Where Its Files Live") and the API keys (docs/voice-llm-allow-list.md "The Keys"). The
/// background app runs it after its guard and before its log, and a console command before it runs, so that whichever
/// starts first moves them.
/// </summary>
internal static class OldName
{
    /// <summary>The app's name before it was renamed.</summary>
    public const string Name = "Quartermaster";

    /// <summary>The log's file name before the app was renamed.</summary>
    public const string LogFileName = "quartermaster.log";

    /// <summary>The previous run's log's file name before the app was renamed.</summary>
    public const string PreviousLogFileName = "quartermaster.1.log";

    /// <summary>The single instance's mutex of a build from before the app was renamed.</summary>
    public const string MutexName = @"Local\Quartermaster.BackgroundApp";

    /// <summary>
    /// Whether a build from before the app was renamed is running, holding <paramref name="name"/>. Its guard has another
    /// name, so it doesn't stop this build starting, and it holds its log open in the old folder, which would make the
    /// move fail and leave the player's data under the old name.
    /// </summary>
    public static bool BuildRunning(string name = MutexName)
    {
        if (!Mutex.TryOpenExisting(name, out var mutex))
        {
            return false;
        }

        mutex.Dispose();
        return true;
    }

    /// <summary>Moves the real folder and the keys in Windows' Credential Manager, and says what became of each.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static List<MoveNote> MoveAll()
    {
        var notes = new List<MoveNote>();
        if (Folder(AppFolder.OldPath, AppFolder.Path) is { } folder)
        {
            notes.Add(folder);
        }

        notes.AddRange(Keys(new CredentialKeyStore(ApiKeys.OldName), new CredentialKeyStore()));
        return notes;
    }

    /// <summary>
    /// Moves the folder at <paramref name="oldPath"/> to <paramref name="newPath"/> in one rename, when the old one is
    /// there and the new one isn't, and renames the logs in it to the new names. With both there, nothing moves. A
    /// move that fails leaves the old folder whole. Null when there is no old folder.
    /// </summary>
    /// <param name="move">The rename; <see cref="Directory.Move"/> unless a test stands in for it.</param>
    public static MoveNote? Folder(string oldPath, string newPath, Action<string, string>? move = null)
    {
        if (!Directory.Exists(oldPath))
        {
            return null;
        }

        if (Path.Exists(newPath))
        {
            return new(true, "The app's folder under its old name was left as it is, since the folder under its new name is already there");
        }

        try
        {
            (move ?? Directory.Move)(oldPath, newPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new(true, $"The app's folder under its old name can't be moved ({e.GetType().Name}), so the app uses a new, empty folder");
        }

        RenameLog(newPath, LogFileName, AppLog.FileName);
        RenameLog(newPath, PreviousLogFileName, AppLog.PreviousFileName);
        return new(false, "The app's folder was moved from its old name");
    }

    /// <summary>
    /// Moves each service's key kept under the old name to the new one, when none is kept there: read, written, then
    /// the old one deleted. With both kept, the old one is deleted when it is the same key, and otherwise left as it is.
    /// </summary>
    public static IEnumerable<MoveNote> Keys(IKeyStore old, IKeyStore current)
    {
        foreach (var service in ApiKeys.Services)
        {
            MoveNote? note;
            try
            {
                note = Key(service, old, current);
            }
            catch (KeyStoreException e)
            {
                note = new(true, $"The {service} key under the app's old name can't be moved ({e.GetType().Name})");
            }

            if (note is { } moved)
            {
                yield return moved;
            }
        }
    }

    private static MoveNote? Key(string service, IKeyStore old, IKeyStore current)
    {
        if (!old.Has(service))
        {
            return null;
        }

        if (old.Read(service) is not { } key)
        {
            return null;
        }

        if (current.Has(service))
        {
            return current.Read(service) == key
                ? Delete(service, old, $"The {service} key under the app's old name was deleted, since the same key is kept under its new name")
                : new(true, $"The {service} key under the app's old name was left as it is, since another is kept under its new name");
        }

        current.Write(service, key);
        return Delete(service, old, $"The {service} key was moved from the app's old name");
    }

    /// <summary>Deletes the key under the old name once it is kept under the new one, saying so.</summary>
    private static MoveNote Delete(string service, IKeyStore old, string done)
    {
        try
        {
            old.Remove(service);
            return new(false, done);
        }
        catch (KeyStoreException e)
        {
            return new(true, $"The {service} key is kept under the app's new name, but the one under its old name can't be deleted ({e.GetType().Name})");
        }
    }

    /// <summary>
    /// Renames a log the move carried to its new name, as the app would have kept it. One that can't be renamed stays
    /// under its old name, since the folder has moved all the same.
    /// </summary>
    private static void RenameLog(string folder, string oldName, string newName)
    {
        var oldPath = Path.Combine(folder, oldName);
        try
        {
            if (File.Exists(oldPath))
            {
                File.Move(oldPath, Path.Combine(folder, newName));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Left under its old name: a log is not worth stopping the start for.
        }
    }
}
