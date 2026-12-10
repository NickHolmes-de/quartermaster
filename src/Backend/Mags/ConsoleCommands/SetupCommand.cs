using System.CommandLine;
using System.Globalization;
using Mags.App;
using Mags.Voice.Recognition;
using Mags.Voice.Speaking;
using Mags.VoiceFiles;

namespace Mags.ConsoleCommands;

/// <summary>
/// <c>Mags.exe setup [--keep-open]</c>: fetches voice's model files that are missing or fail their check, on
/// the player's consent (docs/voice.md "Setting Voice Up", docs/voice-listening.md "The Speech Model" and docs/voice-speaking.md "The Speaking
/// Voice"). It shows each download with its size and host and asks once; a file is kept only once it matches its pin.
/// Then it checks what is in place, and offers to make the clips and play the test speech. Nothing is fetched without
/// the player's yes, and nothing of it reaches the app's log. The downloads are <see cref="VoiceDownloads"/>, which
/// the settings window's Voice Files page runs too.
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

    private readonly VoiceDownloads _downloads = new(files, folder, downloader, extractor);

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
        using var hold = _downloads.Hold();
        if (hold is null)
        {
            output.WriteLine("Voice's files are being fetched from the settings window. Run setup again once that ends.");
            return 1;
        }

        _downloads.ClearUnfinished();

        output.WriteLine("Checking voice's model files in the app's folder...");
        var (downloads, kokoroByHand) = _downloads.Missing();
        if (kokoroByHand)
        {
            output.WriteLine($"Windows' tar.exe is not on this PC, so Kokoro's files can't be unpacked. Place {Names(files.KokoroFiles)}");
            output.WriteLine($"by hand in \"{SynthesisFiles.FolderName}\" in the app's folder, from sherpa-onnx's {files.ArchiveFolder} package.");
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
    private async Task<bool> FetchAllAsync(IReadOnlyList<PinnedDownload> downloads, CancellationToken cancellation)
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
            else if (await FetchOneAsync(download, cancellation) is { } part && _downloads.KeepModel(part) is { } why)
            {
                output.WriteLine($"{download.File.Name} can't be put in place: {why}.");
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

        output.WriteLine($"Unpacking {Names(files.KokoroFiles)}...");
        var unpacked = _downloads.UnpackKokoro(archive);
        foreach (var (file, outcome) in unpacked.Files)
        {
            switch (outcome)
            {
                case UnpackedFile.NotInArchive:
                    output.WriteLine($"{file.Name}: not in the archive.");
                    break;
                case UnpackedFile.NotPinned:
                    output.WriteLine($"{file.Name}: not the file pinned, so it was not kept.");
                    break;
                case UnpackedFile.NotPlaced:
                    output.WriteLine($"{file.Name} can't be put in place.");
                    break;
            }
        }

        if (unpacked.Failure is { } failure)
        {
            output.WriteLine($"Kokoro's files could not be unpacked: {failure}.");
        }
    }

    /// <summary>Fetches one download with its progress shown; the checked temporary file, or null when it failed.</summary>
    private async Task<string?> FetchOneAsync(PinnedDownload download, CancellationToken cancellation)
    {
        var shown = -1L;
        var result = await _downloads.FetchAsync(download, written =>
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

    /// <summary>Says what is in place, and when it all is, offers the clips and the test speech, and names the next steps.</summary>
    private int End(bool offer, Func<int> makeClips, Func<int> testSpeech)
    {
        output.WriteLine();
        var missing = 0;
        foreach (var (file, passes) in _downloads.InPlace())
        {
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

        output.WriteLine("Then, if not done yet: pick a push-to-talk button (\"mags voice pick private\"), check the voice");
        output.WriteLine("chat's mute key (\"mags voice mute-key\"), set the Anthropic key for questions (\"mags key");
        output.WriteLine("set anthropic\"), see which phrases need a key bound in the game (\"mags voice check\"), and");
        output.WriteLine("pick \"Try voice again\" in the tray, so that the running app takes up the files.");
        return 0;
    }

    private bool Ask(string question)
    {
        output.Write(question);
        return input.ReadLine()?.Trim() is "y" or "Y" or "yes";
    }

    private static string Names(IReadOnlyList<PinnedFile> files) =>
        string.Join(", ", files.Take(files.Count - 1).Select(f => f.Name)) + " and " + files[^1].Name;

    private static string Megabytes(long bytes) => string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024.0):0} MB");
}
