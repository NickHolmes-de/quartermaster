using System.Globalization;
using Quartermaster.App;
using Quartermaster.Ledger;
using Quartermaster.Places;
using Quartermaster.Store.Sqlite;
using Quartermaster.Voice.Llm;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.ConsoleCommands;

/// <summary>The words of one source of names that neither lexicon holds, distinct and lower-cased, and how many names it had.</summary>
internal sealed record GapSource(string Name, int Names, IReadOnlyList<string> Words);

/// <summary>
/// <c>Quartermaster.exe voice lexicon-gaps [--list]</c>: how many distinct words of the names the app can speak are in
/// neither Kokoro's lexicon nor the game's, by source (docs/voice-speaking.md "The Speaking Voice"). Each name is made
/// ready as the voice makes it ready and split as <see cref="Lexicon.Prepare"/> splits it. <c>--list</c> prints the
/// words too: they are CIG's names from the player's own store and ledger, so they reach the console only, never a file
/// or the app's log (DATA-5).
/// </summary>
internal static class LexiconGaps
{
    /// <summary>
    /// The places, ships and factions, and the app's own text, each split into the words the lexicon lacks. The ships
    /// and factions are each context's ship and each contract's issuer and giver in the ledger, and every faction the
    /// game's data names for a contract (ADR 0029).
    /// </summary>
    /// <param name="storeFactions">The game's data's factions of contracts; none by default.</param>
    public static IReadOnlyList<GapSource> Count(Lexicon lexicon, IReadOnlyList<PlaceStore> stores, IReadOnlyList<LedgerRecord> records, ContractFactions? storeFactions = null)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(stores);
        ArgumentNullException.ThrowIfNull(records);

        var places = stores.SelectMany(s => s.Places).Select(p => SpokenText.Name(p.Name));
        var ships = records.Select(r => r.At?.Ship).OfType<string>().Select(SpokenText.ShipName);
        var factions = records
            .SelectMany(r => new[] { r.Issuer, r.At?.Contract?.Issuer, ContractDefinition.Giver(r.Definition) })
            .OfType<string>()
            .Concat((storeFactions ?? ContractFactions.None).Names)
            .Select(SpokenText.Name);
        return
        [
            Source("places", lexicon, places),
            Source("ships", lexicon, ships),
            Source("factions", lexicon, factions),
            Source("the app's own text", lexicon, OwnText()),
        ];
    }

    /// <summary>
    /// The text the app itself can say: every clip's words, the test speech, the debriefs' fallbacks for each activity,
    /// and the words of figures, ordinals and months as <see cref="SpokenText.ForVoice"/> writes them.
    /// </summary>
    internal static IEnumerable<string> OwnText()
    {
        foreach (var clip in ClipTable.All)
        {
            yield return clip.Words;
        }

        yield return VoiceCommand.TestAnswer;
        foreach (var activity in Activities.All)
        {
            var run = new RunResult(activity, null, null, "2026-11-28", "12,400", "0.6", "20,700", "0");
            yield return Debriefs.Fallback(new RunDebriefFigures(run, "3rd", "10", "18,000"));
        }

        yield return Debriefs.Fallback(new SessionDebriefFigures("2.5", [], null, "4", "51,000", "20,400", "0", "3", "1", "0"));
        var figures = Enumerable.Range(0, 21)
            .Concat(Enumerable.Range(3, 7).Select(t => t * 10))
            .Select(n => n.ToString(CultureInfo.InvariantCulture))
            .Concat(["100", "1,000", "1,000,000", "1,000,000,000", "0.6", "12%"])
            .Concat(Enumerable.Range(1, 31).Select(Ordinal))
            .Concat(Enumerable.Range(1, 12).Select(m => string.Create(CultureInfo.InvariantCulture, $"2026-{m:00}")));
        yield return string.Join(", ", figures);
    }

    private static string Ordinal(int n) => string.Create(CultureInfo.InvariantCulture, $"{n}{(n % 100) switch
    {
        11 or 12 or 13 => "th",
        _ => (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" },
    }}");

    private static GapSource Source(string name, Lexicon lexicon, IEnumerable<string> names)
    {
        var distinct = names.Distinct(StringComparer.Ordinal).ToList();
        var words = distinct
            .SelectMany(n => lexicon.Unknown(SpokenText.ForVoice(n)))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
        return new GapSource(name, distinct.Count, words);
    }

    /// <summary>The counts by source and in all, and with <paramref name="list"/> each source's words, one a line.</summary>
    public static void Write(IReadOnlyList<GapSource> sources, bool list, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(output);
        output.WriteLine("Distinct words in neither lexicon, which the voice would spell out:");
        foreach (var source in sources)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {source.Name}: {source.Words.Count}, of {source.Names} names"));
        }

        var all = sources.SelectMany(s => s.Words).Distinct(StringComparer.Ordinal).Count();
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  in all: {all}"));
        if (!list)
        {
            return;
        }

        foreach (var source in sources.Where(s => s.Words.Count > 0))
        {
            output.WriteLine();
            output.WriteLine($"{source.Name}:");
            foreach (var word in source.Words)
            {
                output.WriteLine(word);
            }
        }
    }

    /// <summary>
    /// Counts the gaps from the player's voice files, stores and ledger, and writes them. Exits 0 when it counted, and
    /// 1 when a lexicon can't be read. A store or a ledger that is missing or unreadable counts no names, with a note.
    /// </summary>
    public static async Task<int> RunAsync(string appFolder, string libraryFolder, bool list, TextWriter output, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(output);
        Lexicon lexicon;
        try
        {
            lexicon = Lexicon.Read(
                Path.Combine(appFolder, SynthesisFiles.FolderName, SynthesisFiles.KokoroLexicon.Name),
                Path.Combine(libraryFolder, SynthesisFiles.GameLexicon));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            output.WriteLine($"A lexicon can't be read: {e.GetType().Name}. Kokoro's is in \"{SynthesisFiles.FolderName}\" in the app's folder, which \"quartermaster setup\" fetches.");
            return 1;
        }

        var stores = new List<PlaceStore>();
        foreach (var path in UniverseFile.Paths(appFolder))
        {
            try
            {
                stores.Add(UniverseFile.Read(path));
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or SqliteLoadException or SqliteException)
            {
                output.WriteLine($"The game's data can't be read: {e.GetType().Name}.");
            }
        }

        if (stores.Count == 0)
        {
            output.WriteLine($"No game data: build it with \"quartermaster {GameDataCommand.UpdateCommand}\".");
        }

        IReadOnlyList<LedgerRecord> records = [];
        try
        {
            records = (await LedgerFile.ReadAsync(Path.Combine(appFolder, LedgerFile.FileName), Task.Delay, cancellation)).Records;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            output.WriteLine($"The ledger can't be read: {e.GetType().Name}.");
        }

        Write(Count(lexicon, stores, records, ContractFactionFiles.Read(UniverseFile.Paths(appFolder))), list, output);
        return 0;
    }

    /// <summary>Runs <see cref="RunAsync"/> on the app's folder and the executable's.</summary>
    public static Task<int> RunNowAsync(bool list, CancellationToken cancellation) =>
        RunAsync(AppFolder.Path, AppContext.BaseDirectory, list, Console.Out, cancellation);
}
