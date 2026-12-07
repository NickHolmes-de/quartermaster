using System.Text;
using Quartermaster.Store.Queries;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Voice.Llm;

/// <summary>One name of <c>ships</c>, <c>components</c> or <c>items</c>, the view that holds it and, but for a ship, its type.</summary>
/// <param name="Name">The name as the view holds it, cleaned as a <c>GameName</c> is.</param>
/// <param name="View">The view: <c>ships</c>, <c>components</c> or <c>items</c>.</param>
/// <param name="Type">The type as the view's <c>type</c> column has it; null for a ship, or an item with none.</param>
public sealed record HeldName(string Name, string View, string? Type);

/// <summary>
/// The names of the universe's ships, components and items, and the line that says which of them the player's words
/// hold (ADR 0039, docs/crew-member-query.md "The Universe's Views"): sent after the player's words with the first
/// request, so that a name said without its kind ("the Tempest") goes to the view that holds it on the first query.
/// <para>
/// A name of two words or more matches the player's words when they hold it whole, its words in order; and any name
/// matches when they hold one of its words, of three letters or more, that is a word of at most four names, so that
/// "Anvil" or "Shield" adds nothing, even where "Shield" is a name of its own. Case is
/// ignored, and words are split at anything but a letter or digit, so that "the Tempest's" holds "Tempest". At most four
/// names are sent: those said whole first, then those with the most of their words said, then the earliest said.
/// </para>
/// </summary>
public sealed class UniverseNames
{
    /// <summary>The most names one word may match and still give them, so that a common word gives nothing.</summary>
    public const int MostNamesOfAWord = 4;

    /// <summary>The most names one line sends, so that a sentence of common words can't fill the request.</summary>
    public const int MostNames = 4;

    /// <summary>The fewest letters a word of a name needs to match on its own, so that "s" or "Mk" matches nothing.</summary>
    public const int LeastWordLength = 3;

    /// <summary>How the line starts.</summary>
    public const string Start = "Names the books hold: ";

    /// <summary>
    /// The views a name is read from, each with its name's column and its type's, as the line names them. Each is over the
    /// universe's file alone, the records of the player's own archive, so that the line is not text from the game and
    /// stops no action (GAME-16, ADR 0041): a view of a source others can write, such as UEX's names or a name a player
    /// gave a ship, is never added here.
    /// </summary>
    private static readonly (string View, string Column, string? Type)[] Views =
        [("ships", "name", null), ("components", "component", "type"), ("items", "item", "type")];

    /// <summary>No names: nothing matches.</summary>
    public static UniverseNames None { get; } = new([]);

    private readonly Dictionary<string, List<Entry>> _byWord = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Entry>> _byFirstWord = new(StringComparer.Ordinal);

    /// <param name="held">Each name with its view and type; a name held twice in one view with one type counts once.</param>
    public UniverseNames(IEnumerable<HeldName> held)
    {
        ArgumentNullException.ThrowIfNull(held);
        var entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in held)
        {
            var words = Words(name.Name);
            if (words.Count == 0)
            {
                continue;
            }

            if (!entries.TryGetValue(name.Name, out var entry))
            {
                entry = new Entry(name.Name, words);
                entries[name.Name] = entry;
                Add(_byFirstWord, words[0], entry);
                foreach (var word in words.Where(w => w.Length >= LeastWordLength).Distinct())
                {
                    Add(_byWord, word, entry);
                }
            }

            if (!entry.Held.Contains((name.View, name.Type)))
            {
                entry.Held.Add((name.View, name.Type));
            }
        }

        Count = entries.Count;
    }

    /// <summary>How many names, each counted once whatever views hold it.</summary>
    public int Count { get; }

    /// <summary>
    /// Reads the names of <c>ships</c>, <c>components</c> and <c>items</c> on the queries' guarded connection, so that
    /// the lookup reads only what a query may; each view's read has a query's 250 ms.
    /// </summary>
    /// <exception cref="QueryRefusedException">A read was refused or took too long.</exception>
    public static UniverseNames Read(QueryConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var held = new List<HeldName>();
        foreach (var (view, column, type) in Views)
        {
            var rows = connection.Run($"SELECT DISTINCT {column}{(type is null ? string.Empty : ", " + type)} FROM {view}", int.MaxValue);
            foreach (var row in rows.Rows)
            {
                if (row[0] is string name && SpokenText.Name(name) is { Length: > 0 } cleaned)
                {
                    held.Add(new(cleaned, view, type is not null && row[1] is string kind && SpokenText.Name(kind) is { Length: > 0 } typed ? typed : null));
                }
            }
        }

        return new UniverseNames(held);
    }

    /// <summary>
    /// The line of the names the player's words hold, each with the views that hold it and its type, with no figure:
    /// <c>Names the books hold: "Tempest" is a PowerPlant in components and items.</c>; null when they hold none.
    /// </summary>
    public string? Line(string words)
    {
        var sent = Sent(words);
        return sent.Count == 0 ? null : Start + string.Join("; ", sent.Select(Said)) + ".";
    }

    /// <summary>
    /// The names the line of <paramref name="words"/> sends, as the views hold them, in the line's order; none when it
    /// sends none. <c>Answers</c> hands them to <c>measure-llm</c>'s number check, which takes them out of a sentence as
    /// it does a result's names (#521).
    /// </summary>
    public IReadOnlyList<string> NamesSent(string words) => [.. Sent(words).Select(e => e.Name)];

    /// <summary>The entries the player's words hold, at most <see cref="MostNames"/>, in the order they were first said.</summary>
    private List<Entry> Sent(string words)
    {
        ArgumentNullException.ThrowIfNull(words);
        var said = Words(words);
        var found = new Dictionary<Entry, Match>();
        for (var i = 0; i < said.Count; i++)
        {
            if (_byFirstWord.TryGetValue(said[i], out var starting))
            {
                foreach (var entry in starting.Where(e => e.Words.Count > 1 && said.Skip(i).Take(e.Words.Count).SequenceEqual(e.Words)))
                {
                    found[entry] = Found(found, entry, i) with { Whole = true };
                }
            }

            if (_byWord.TryGetValue(said[i], out var holding) && holding.Count <= MostNamesOfAWord)
            {
                foreach (var entry in holding)
                {
                    var match = Found(found, entry, i);
                    found[entry] = match with { Words = match.Words.Add(said[i]) };
                }
            }
        }

        return [.. found
            .OrderByDescending(f => f.Value.Whole)
            .ThenByDescending(f => f.Value.Words.Count)
            .ThenBy(f => f.Value.First)
            .Take(MostNames)
            .OrderBy(f => f.Value.First)
            .Select(f => f.Key)];
    }

    /// <summary>One name said: <c>"Tempest" is a PowerPlant in components and items</c>.</summary>
    private static string Said(Entry entry)
    {
        var text = new StringBuilder($"\"{entry.Name}\" is ");
        var kinds = entry.Held
            .GroupBy(h => h.View == "ships" ? "ship" : string.IsNullOrWhiteSpace(h.Type) ? null : h.Type)
            .Select(g => (g.Key is { } kind ? Article(kind) + " " + kind + " in " : "in ") + string.Join(" and ", g.Select(h => h.View)));
        return text.Append(string.Join(", and ", kinds)).ToString();
    }

    private static string Article(string kind) => "AEIOUaeiou".Contains(kind[0], StringComparison.Ordinal) ? "an" : "a";

    private static Match Found(Dictionary<Entry, Match> found, Entry entry, int at) =>
        found.TryGetValue(entry, out var match) ? match : new Match(false, [], at);

    private static void Add(Dictionary<string, List<Entry>> index, string word, Entry entry)
    {
        if (!index.TryGetValue(word, out var list))
        {
            list = [];
            index[word] = list;
        }

        list.Add(entry);
    }

    /// <summary>The words of a text, lower case, split at anything but a letter or a digit.</summary>
    private static List<string> Words(string text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        foreach (var c in text)
        {
            if (char.IsLetterOrDigit(c))
            {
                word.Append(char.ToLowerInvariant(c));
            }
            else if (word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }

        if (word.Length > 0)
        {
            words.Add(word.ToString());
        }

        return words;
    }

    /// <summary>A name, as first held, its words, and each view that holds it with its type there.</summary>
    private sealed class Entry(string name, List<string> words)
    {
        public string Name { get; } = name;

        public List<string> Words { get; } = words;

        public List<(string View, string? Type)> Held { get; } = [];
    }

    /// <summary>How a name was said: whole, by which of its words, and where it was first said.</summary>
    private readonly record struct Match(bool Whole, System.Collections.Immutable.ImmutableHashSet<string> Words, int First);
}
