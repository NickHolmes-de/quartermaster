using System.CommandLine;
using System.Globalization;
using Quartermaster.App;
using Quartermaster.Voice.Recognition;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.ConsoleCommands;

/// <summary>What setup fetches: the speech model, and the archive Kokoro's files are kept from.</summary>
internal sealed record SetupFiles(PinnedDownload Model, PinnedDownload Archive, string ArchiveFolder, IReadOnlyList<PinnedFile> KokoroFiles)
{
    /// <summary>The files the code pins (<see cref="SpeechFiles"/>, <see cref="SynthesisFiles"/>).</summary>
    public static SetupFiles Pinned { get; } = new(SpeechFiles.ModelDownload, SynthesisFiles.ArchiveDownload, SynthesisFiles.ArchiveFolder, SynthesisFiles.ModelFiles);
}

/// <summary>
/// <c>Quartermaster.exe setup [--keep-open]</c>: fetches voice's model files that are missing or fail their check, on
/// the player's consent (ADR 0016, docs/voice-listening.md "The Speech Model" and docs/voice-speaking.md "The Speaking
/// Voice"). It shows each download with its size and host and asks once; a file is kept only once it matches its pin.
/// Then it checks what is in place, and offers to make the clips and play the test speech. Nothing is fetched without
/// the player's yes, and nothing of it reaches the app's log.
/// </summary>
internal sealed class SetupCommand(
    SetupFiles files,
    string folder,
    ModelDownloader downloader,
    IArchiveExtractor extractor,
    bool interactive,
    TextReader input,
    TextWriter output)
{
    public const string Name = "setup";

    /// <summary>The prefix of the temporary folder the archive is unpacked into.</summary>
    private const string UnpackPrefix = "kokoro-setup.";

    public static Command Create()
    {
        var session = new ConsoleSession();
        var command = new Command(Name, "Fetch voice's model files that are missing, once you agree, and check what is in place.")
        {
            session.KeepOpen,
        };
        command.SetAction((parse, cancellation) => session.RunAsync(parse, async () =>
        {
            using var downloader = new ModelDownloader(ModelDownloader.Handler());
            var setup = new SetupCommand(SetupFiles.Pinned, AppFolder.Path, downloader, new TarExtractor(), !Console.IsInputRedirected, Console.In, Console.Out);
            return await setup.RunAsync(VoiceCommand.MakeClipsNow, () => VoiceCommand.TestSpeechNow(), cancellation);
        }));
        return command;
    }

    private string ModelPath => Path.Combine(folder, files.Model.File.Name);

    private string KokoroFolder => Path.Combine(folder, SynthesisFiles.FolderName);

    /// <summary>
    /// Runs setup. Exits 0 when every model file is in place and passes its check at the end, and 1 when one is not,
    /// as when the player said no or a download failed.
    /// </summary>
    /// <param name="makeClips">Makes the clips, as <c>voice clips</c> does, when the player asks for it.</param>
    /// <param name="testSpeech">Plays the test speech, as <c>voice test-speech</c> does, when the player asks for it.</param>
    public async Task<int> RunAsync(Func<int> makeClips, Func<int> testSpeech, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(makeClips);
        ArgumentNullException.ThrowIfNull(testSpeech);
        Directory.CreateDirectory(folder);
        ClearUnfinished();

        output.WriteLine("Checking voice's model files in the app's folder...");
        var needModel = !Passes(files.Model.File, ModelPath);
        var needKokoro = files.KokoroFiles.Any(f => !Passes(f, Path.Combine(KokoroFolder, f.Name)));
        if (needKokoro && !extractor.Available)
        {
            output.WriteLine($"Windows' tar.exe is not on this PC, so Kokoro's files can't be unpacked. Place {Names(files.KokoroFiles)}");
            output.WriteLine($"by hand in \"{SynthesisFiles.FolderName}\" in the app's folder, from sherpa-onnx's {files.ArchiveFolder} package.");
            needKokoro = false;
        }

        var downloads = new List<PinnedDownload>();
        if (needModel)
        {
            downloads.Add(files.Model);
        }

        if (needKokoro)
        {
            downloads.Add(files.Archive);
        }

        if (downloads.Count == 0)
        {
            output.WriteLine("Nothing to fetch.");
        }
        else if (!await FetchAllAsync(downloads, cancellation))
        {
            return End(offer: false, makeClips, testSpeech);
        }

        return End(offer: true, makeClips, testSpeech);
    }

    /// <summary>Shows the downloads, asks once, and fetches them on a yes. False when the player did not agree.</summary>
    private async Task<bool> FetchAllAsync(List<PinnedDownload> downloads, CancellationToken cancellation)
    {
        output.WriteLine("Voice needs these downloads, since its files are missing or fail their check:");
        foreach (var download in downloads)
        {
            var kept = download == files.Archive ? $", of which only {Names(files.KokoroFiles)} are kept" : string.Empty;
            output.WriteLine($"  {download.File.Name}, {Megabytes(download.Size)}, from {download.Address.Host}{kept}");
        }

        output.WriteLine($"In all {Megabytes(downloads.Sum(d => d.Size))}. Each is checked against the SHA-256 the app pins before it is kept.");
        if (!interactive)
        {
            output.WriteLine("Setup must be answered in the console, not from a file or a pipe, so nothing was fetched.");
            return false;
        }

        output.Write("Download them? [y/N] ");
        if (input.ReadLine()?.Trim() is not ("y" or "Y" or "yes"))
        {
            output.WriteLine("Nothing was fetched. The files can be placed by hand instead, as docs/voice.md \"Setting Voice Up\" says.");
            return false;
        }

        foreach (var download in downloads)
        {
            if (download == files.Archive)
            {
                await FetchKokoroAsync(cancellation);
            }
            else if (await FetchOneAsync(download, cancellation) is { } part)
            {
                Keep(download.File, part, ModelPath);
            }
        }

        return true;
    }

    /// <summary>Fetches the archive, unpacks only Kokoro's files, keeps each that passes its pin, and deletes the rest.</summary>
    private async Task FetchKokoroAsync(CancellationToken cancellation)
    {
        if (await FetchOneAsync(files.Archive, cancellation) is not { } archive)
        {
            return;
        }

        var unpacked = Path.Combine(folder, UnpackPrefix + Path.GetRandomFileName());
        try
        {
            Directory.CreateDirectory(unpacked);
            output.WriteLine($"Unpacking {Names(files.KokoroFiles)}...");
            extractor.Extract(archive, unpacked, [.. files.KokoroFiles.Select(f => files.ArchiveFolder + "/" + f.Name)]);
            Directory.CreateDirectory(KokoroFolder);
            foreach (var file in files.KokoroFiles)
            {
                var path = Path.Combine(unpacked, files.ArchiveFolder, file.Name);
                if (!File.Exists(path))
                {
                    output.WriteLine($"{file.Name}: not in the archive.");
                }
                else if (!Passes(file, path))
                {
                    output.WriteLine($"{file.Name}: not the file pinned, so it was not kept.");
                }
                else
                {
                    Keep(file, path, Path.Combine(KokoroFolder, file.Name));
                }
            }
        }
        catch (IOException e)
        {
            output.WriteLine($"Kokoro's files could not be unpacked: {e.Message}.");
        }
        finally
        {
            ModelDownloader.Delete(archive);
            DeleteFolder(unpacked);
        }
    }

    /// <summary>Fetches one download with its progress shown; the checked temporary file, or null when it failed.</summary>
    private async Task<string?> FetchOneAsync(PinnedDownload download, CancellationToken cancellation)
    {
        var shown = -1L;
        var result = await downloader.FetchAsync(download, folder, written =>
        {
            var percent = written * 100 / download.Size;
            if (percent != shown)
            {
                shown = percent;
                output.Write(string.Create(CultureInfo.InvariantCulture, $"\r{download.File.Name}: {percent}%"));
            }
        }, cancellation);
        output.WriteLine();
        output.WriteLine(result.Outcome switch
        {
            DownloadOutcome.Checked => $"{download.File.Name}: fetched, and it matches its pin.",
            DownloadOutcome.FailedPin => $"{download.File.Name}: not the file pinned, so it was deleted.",
            DownloadOutcome.TooLarge => $"{download.File.Name}: larger than the file pinned, so it was deleted.",
            _ => $"{download.File.Name}: not fetched, since {result.Why}.",
        });
        return result.Outcome == DownloadOutcome.Checked ? result.Path : null;
    }

    /// <summary>Moves a checked file into place, replacing one that failed its check.</summary>
    private void Keep(PinnedFile file, string from, string to)
    {
        try
        {
            File.Move(from, to, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            output.WriteLine($"{file.Name} can't be put in place: {e.GetType().Name}.");
            ModelDownloader.Delete(from);
        }
    }

    /// <summary>Says what is in place, and when it all is, offers the clips and the test speech, and names the next steps.</summary>
    private int End(bool offer, Func<int> makeClips, Func<int> testSpeech)
    {
        output.WriteLine();
        var all = new List<(PinnedFile File, string Path)> { (files.Model.File, ModelPath) };
        all.AddRange(files.KokoroFiles.Select(f => (f, Path.Combine(KokoroFolder, f.Name))));
        var missing = 0;
        foreach (var (file, path) in all)
        {
            var passes = Passes(file, path);
            missing += passes ? 0 : 1;
            output.WriteLine($"  {file.Name}: {(passes ? "in place" : "missing or not the file pinned")}");
        }

        if (missing > 0)
        {
            output.WriteLine("Voice stays off until the speech model is in place, and answers are not spoken until Kokoro's files are.");
            return 1;
        }

        output.WriteLine("Every model file is in place.");
        if (offer && interactive)
        {
            if (Ask("Make the clips now? [y/N] "))
            {
                makeClips();
            }

            if (Ask("Play the test speech? [y/N] "))
            {
                testSpeech();
            }
        }

        output.WriteLine("Then, if not done yet: pick a push-to-talk button (\"quartermaster voice pick private\"), check the voice");
        output.WriteLine("chat's mute key (\"quartermaster voice mute-key\"), set the Anthropic key for questions (\"quartermaster key");
        output.WriteLine("set anthropic\"), see which phrases need a key bound in the game (\"quartermaster voice check\"), and");
        output.WriteLine("quit the app from the tray and start it again, so that voice loads with the files.");
        return 0;
    }

    private bool Ask(string question)
    {
        output.Write(question);
        return input.ReadLine()?.Trim() is "y" or "Y" or "yes";
    }

    /// <summary>Clears downloads and unpacked folders a crash or a kill left behind.</summary>
    private void ClearUnfinished()
    {
        foreach (var part in Directory.EnumerateFiles(folder, "*" + ModelDownloader.PartExtension))
        {
            ModelDownloader.Delete(part);
        }

        foreach (var unpacked in Directory.EnumerateDirectories(folder, UnpackPrefix + "*"))
        {
            DeleteFolder(unpacked);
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
            // Left for the next run of setup.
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

    private static string Names(IReadOnlyList<PinnedFile> files) =>
        string.Join(", ", files.Take(files.Count - 1).Select(f => f.Name)) + " and " + files[^1].Name;

    private static string Megabytes(long bytes) => string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024.0):0} MB");
}
