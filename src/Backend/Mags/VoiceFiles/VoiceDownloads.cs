using Mags.Voice.Recognition;
using Mags.Voice.Speaking;

namespace Mags.VoiceFiles;

/// <summary>What the downloads fetch: the speech model, and the archive Kokoro's files are kept from.</summary>
internal sealed record SetupFiles(PinnedDownload Model, PinnedDownload Archive, string ArchiveFolder, IReadOnlyList<PinnedFile> KokoroFiles)
{
    /// <summary>The files the code pins (<see cref="SpeechFiles"/>, <see cref="SynthesisFiles"/>).</summary>
    public static SetupFiles Pinned { get; } = new(SpeechFiles.ModelDownload, SynthesisFiles.ArchiveDownload, SynthesisFiles.ArchiveFolder, SynthesisFiles.ModelFiles);
}

/// <summary>
/// What is missing: the downloads that would place it, and whether Kokoro's files are missing on a PC that can't
/// unpack them, so that they must be placed by hand.
/// </summary>
internal sealed record MissingFiles(IReadOnlyList<PinnedDownload> Downloads, bool KokoroByHand);

/// <summary>What became of one of Kokoro's files unpacked from the archive.</summary>
internal enum UnpackedFile
{
    /// <summary>It matched its pin and was moved into place.</summary>
    Kept,

    /// <summary>The archive did not hold it.</summary>
    NotInArchive,

    /// <summary>It was not the file pinned, so it was not kept.</summary>
    NotPinned,

    /// <summary>It matched, but could not be moved into place.</summary>
    NotPlaced,
}

/// <summary>Kokoro's archive unpacked: each file's fate, or why the archive could not be unpacked.</summary>
internal sealed record KokoroUnpacked(IReadOnlyList<(PinnedFile File, UnpackedFile Outcome)> Files, string? Failure);

/// <summary>
/// Voice's downloads, as both <c>mags setup</c> and the settings window's Voice Files page run them (docs/voice.md "Setting Voice Up", ADR 0052,
/// CLOUD-12): which files are missing or fail their check, each fetched through <see cref="ModelDownloader"/>, the
/// speech model moved into place, and Kokoro's archive unpacked with only its pinned files kept. Each file is kept only
/// once it matches its pin, and every temporary file and folder is deleted, as a crash's are at the next run.
/// </summary>
internal sealed class VoiceDownloads(SetupFiles files, string folder, ModelDownloader downloader, IArchiveExtractor extractor)
{
    /// <summary>The prefix of the temporary folder the archive is unpacked into.</summary>
    public const string UnpackPrefix = "kokoro-setup.";

    /// <summary>The file held open while one run fetches, so that <c>mags setup</c> and the app never fetch at once.</summary>
    public const string HoldName = "voice-downloads.lock";

    /// <summary>What is fetched.</summary>
    public SetupFiles Files => files;

    /// <summary>Whether Kokoro's archive can be unpacked on this PC.</summary>
    public bool CanUnpack => extractor.Available;

    private string ModelPath => Path.Combine(folder, files.Model.File.Name);

    private string KokoroFolder => Path.Combine(folder, SynthesisFiles.FolderName);

    /// <summary>
    /// The downloads needed: the speech model when it is missing or fails its check, and Kokoro's archive when one of
    /// its files does and it can be unpacked. Each file is read whole to check it, so this is never called on the
    /// dispatcher.
    /// </summary>
    public MissingFiles Missing()
    {
        var downloads = new List<PinnedDownload>();
        if (!Passes(files.Model.File, ModelPath))
        {
            downloads.Add(files.Model);
        }

        var needKokoro = files.KokoroFiles.Any(f => !Passes(f, Path.Combine(KokoroFolder, f.Name)));
        if (needKokoro && CanUnpack)
        {
            downloads.Add(files.Archive);
        }

        return new(downloads, KokoroByHand: needKokoro && !CanUnpack);
    }

    /// <summary>Each model file, and whether it is in place and passes its check.</summary>
    public IReadOnlyList<(PinnedFile File, bool InPlace)> InPlace()
    {
        var all = new List<(PinnedFile File, bool InPlace)> { (files.Model.File, Passes(files.Model.File, ModelPath)) };
        all.AddRange(files.KokoroFiles.Select(f => (f, Passes(f, Path.Combine(KokoroFolder, f.Name)))));
        return all;
    }

    /// <summary>
    /// Fetches <paramref name="download"/> into a temporary file in the app's folder, reporting the bytes written; the
    /// checked temporary file is in the result's path, for <see cref="KeepModel"/> or <see cref="UnpackKokoro"/>.
    /// </summary>
    public Task<Download> FetchAsync(PinnedDownload download, Action<long> progress, CancellationToken cancellation) =>
        downloader.FetchAsync(download, folder, progress, cancellation);

    /// <summary>
    /// Moves the checked speech model into place, replacing one that failed its check; the failure's type when it
    /// could not be, when the temporary file is deleted.
    /// </summary>
    public string? KeepModel(string checkedFile) => Keep(checkedFile, ModelPath);

    /// <summary>
    /// Unpacks only Kokoro's files from the checked archive into a temporary folder, keeps each that passes its pin,
    /// and deletes the archive and the folder.
    /// </summary>
    public KokoroUnpacked UnpackKokoro(string archive)
    {
        var unpacked = Path.Combine(folder, UnpackPrefix + Path.GetRandomFileName());
        var outcomes = new List<(PinnedFile, UnpackedFile)>();
        try
        {
            Directory.CreateDirectory(unpacked);
            extractor.Extract(archive, unpacked, [.. files.KokoroFiles.Select(f => files.ArchiveFolder + "/" + f.Name)]);
            Directory.CreateDirectory(KokoroFolder);
            foreach (var file in files.KokoroFiles)
            {
                var path = Path.Combine(unpacked, files.ArchiveFolder, file.Name);
                var outcome = !File.Exists(path) ? UnpackedFile.NotInArchive
                    : !Passes(file, path) ? UnpackedFile.NotPinned
                    : Keep(path, Path.Combine(KokoroFolder, file.Name)) is null ? UnpackedFile.Kept
                    : UnpackedFile.NotPlaced;
                outcomes.Add((file, outcome));
            }

            return new(outcomes, null);
        }
        catch (IOException e)
        {
            return new(outcomes, e.Message);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return new(outcomes, e.GetType().Name);
        }
        finally
        {
            ModelDownloader.Delete(archive);
            DeleteFolder(unpacked);
        }
    }

    /// <summary>
    /// Holds the app's folder's downloads for one run, so that <c>mags setup</c> and the settings window's downloads
    /// never clear or replace each other's files; null when another run holds them. The file is deleted as it is let
    /// go, and one a crash left is taken again, since Windows closes it with the process.
    /// </summary>
    public IDisposable? Hold()
    {
        Directory.CreateDirectory(folder);
        try
        {
            return new FileStream(Path.Combine(folder, HoldName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>Clears downloads and unpacked folders a crash or a kill left behind; called only while held.</summary>
    public void ClearUnfinished()
    {
        Directory.CreateDirectory(folder);
        foreach (var part in Directory.EnumerateFiles(folder, "*" + ModelDownloader.PartExtension))
        {
            ModelDownloader.Delete(part);
        }

        foreach (var unpacked in Directory.EnumerateDirectories(folder, UnpackPrefix + "*"))
        {
            DeleteFolder(unpacked);
        }
    }

    /// <summary>Moves a checked file into place; the failure's type when it can't be, and the file is deleted.</summary>
    private static string? Keep(string from, string to)
    {
        try
        {
            File.Move(from, to, overwrite: true);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ModelDownloader.Delete(from);
            return e.GetType().Name;
        }
    }

    private static void DeleteFolder(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Left for the next run, which clears every unfinished download.
        }
    }

    /// <summary>Whether the file is there and matches its pin; one that can't be read does not.</summary>
    private static bool Passes(PinnedFile file, string path)
    {
        try
        {
            return File.Exists(path) && SpeechFiles.Matches(file, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
