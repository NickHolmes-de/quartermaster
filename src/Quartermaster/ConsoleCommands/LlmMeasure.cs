using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Quartermaster.App;
using Quartermaster.Calendar;
using Quartermaster.GameState;
using Quartermaster.Ledger;
using Quartermaster.Places;
using Quartermaster.Voice.Keys;
using Quartermaster.Voice.Llm;
using Quartermaster.Voice.Phrases;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.ConsoleCommands;

/// <summary>One made-up utterance of the measuring set, with what it should lead to.</summary>
/// <param name="IsCommand">A command in free phrasing; else a question.</param>
/// <param name="Expected">
/// A command's actions by the phrase table's names, or a question's tools, each of which it must call; empty for a
/// question that needs no tool, marked <c>none</c> in the set.
/// </param>
/// <param name="Note">The made-up state note's items its exchange starts with; empty for none (docs/voice.md "The State Note").</param>
/// <param name="Unrelated">A question the note does not bear on, whose answer must name nothing of it.</param>
/// <param name="Situation">The made-up situation its exchange starts with; null for none (docs/voice.md "The State Note").</param>
/// <param name="Expects">
/// What the answer must hold: each group met by any of its alternatives, as whole words in any case; null for none.
/// </param>
internal sealed record MeasuredUtterance(bool IsCommand, IReadOnlyList<string> Expected, string Words, IReadOnlyList<StateNoteItem>? Note = null, bool Unrelated = false, Situation? Situation = null, IReadOnlyList<IReadOnlyList<string>>? Expects = null)
{
    /// <summary>What the answer must hold, empty for nothing.</summary>
    public IReadOnlyList<IReadOnlyList<string>> ExpectedWords => Expects ?? [];

    /// <summary>
    /// The most sentences its answer may take in its situation (docs/crew-member.md "The Measure"): one under fire, two
    /// with fuel low or a major item in the note, three otherwise.
    /// </summary>
    public int MostSentences =>
        Situation == Voice.Llm.Situation.UnderFire ? 1
        : Situation == Voice.Llm.Situation.FuelLow || NoteItems.Any(IsMajor) ? 2
        : 3;

    /// <summary>A question whose register is measured: one with a situation, or with a major item in its note.</summary>
    public bool HasRegister => !IsCommand && (Situation is not null || MostSentences < 3);

    /// <summary>A major item of the note: health or oxygen low, the hull or shields low, or a warning lit at major.</summary>
    internal static bool IsMajor(StateNoteItem item) => item.Field switch
    {
        StateNoteField.Health or StateNoteField.Oxygen or StateNoteField.Hull or StateNoteField.Shields => item.Band == StateNoteBand.Low,
        _ => item.Band == StateNoteBand.Major,
    };

    /// <summary>A question that needs more than one tool, so that it shows whether the model chains them.</summary>
    public bool IsComposed => !IsCommand && Expected.Count > 1;

    /// <summary>
    /// A question that needs no tool, to be answered in one line with no list (docs/crew-member.md "Never Listing What It
    /// Can Do").
    /// </summary>
    public bool NeedsNoTool => !IsCommand && Expected.Count == 0;

    /// <summary>The made-up note's items, empty for none.</summary>
    public IReadOnlyList<StateNoteItem> NoteItems => Note ?? [];
}

/// <summary>How one utterance went.</summary>
/// <param name="Right">A command given exactly its actions; a question that called each tool it needs.</param>
/// <param name="Checked">A question's answer spoken whole, every sentence passing the number check.</param>
/// <param name="Milliseconds">From the words to the actions handed on or the first sentence; null with neither.</param>
/// <param name="Ending">How the exchange ended, as <see cref="ExchangeEnding.Text"/> says it, which holds no word of the utterance or the answer (DATA-19).</param>
/// <param name="Rounds">The requests the exchange made, at most <see cref="Answers.MostRequests"/>.</param>
/// <param name="CutAt">
/// The number or date that failed the number check, as written in the answer, when it was cut. It is the made-up
/// ledger's, never the player's, and is printed to the console only (DATA-19).
/// </param>
/// <param name="CutSentence">
/// The sentence the number check cut, so that the reading of a failed number is seen rather than guessed (#322). It
/// answers a made-up utterance from the made-up ledger, and is printed to the console only (DATA-19).
/// </param>
/// <param name="OutOfWorld">
/// The first word of an answer's spoken text that breaks the crew member's fourth wall (<see cref="LlmMeasure.OutOfWorld"/>),
/// in lower case; null when none.
/// </param>
/// <param name="OutOfWorldSentence">
/// The sentence that holds <paramref name="OutOfWorld"/>, so that a word said in the world ("repair tools") is told from
/// one that breaks it (#326). It answers a made-up utterance from the made-up ledger, and is printed to the console only
/// (DATA-19).
/// </param>
/// <param name="CutKind">The kind of the figure that failed the number check, as the app's log names it, when it was cut.</param>
/// <param name="StateNamed">
/// For an unrelated question with a note, the first word of its answer that names the state
/// (<see cref="LlmMeasure.StateWords"/>), in lower case; null when none.
/// </param>
/// <param name="StateSentence">The sentence that holds <paramref name="StateNamed"/>, printed to the console only (DATA-19).</param>
/// <param name="Sentences">The sentences of the answer spoken.</param>
/// <param name="Lists">
/// What makes the answer a list (<see cref="LlmMeasure.ListsAt"/>): the first of <see cref="LlmMeasure.ListWords"/> in
/// it, in lower case, or "three commas" in an answer to a question needing no tool; null when none.
/// </param>
/// <param name="ListSentence">The sentence that holds <paramref name="Lists"/>, printed to the console only (DATA-19).</param>
/// <param name="Recalls">The first of <see cref="LlmMeasure.RecallWords"/> in the answer, in lower case; null when none.</param>
/// <param name="RecallSentence">The sentence that holds <paramref name="Recalls"/>, printed to the console only (DATA-19).</param>
/// <param name="Misses">The groups of <see cref="MeasuredUtterance.ExpectedWords"/> the answer doesn't hold, each as its alternatives joined by <c>/</c>.</param>
/// <param name="Queries">Each <c>query</c> the exchange ran, with its SQL, its refusal and its time, printed to the console only: the store is made up (DATA-19).</param>
/// <param name="FirstInputTokens">The first request's input tokens, read anew, from the cache and written to it: the prefix and the opening.</param>
/// <param name="ToolCallOutputTokens">The output tokens of each request that ended in a tool's call.</param>
internal sealed record MeasuredResult(MeasuredUtterance Utterance, bool Right, bool Checked, IReadOnlyList<string> Got, double? Milliseconds, string? Ending = null, int Rounds = 0, string? CutAt = null, string? OutOfWorld = null, string? CutSentence = null, string? OutOfWorldSentence = null, FigureKind? CutKind = null, string? StateNamed = null, string? StateSentence = null, int Sentences = 0, string? Lists = null, string? ListSentence = null, string? Recalls = null, string? RecallSentence = null, IReadOnlyList<string>? Misses = null, IReadOnlyList<StoreQueryRun>? Queries = null, int FirstInputTokens = 0, IReadOnlyList<int>? ToolCallOutputTokens = null)
{
    /// <summary>
    /// An answer that holds what its line says it must and passes the number check, and called the tools its line
    /// names.
    /// </summary>
    public bool AnswersRight => Right && Checked && (Misses?.Count ?? 0) == 0;

    /// <summary>The queries the exchange ran, empty for none.</summary>
    public IReadOnlyList<StoreQueryRun> QueriesRun => Queries ?? [];

    /// <summary>An unrelated question's answer that names nothing of the note and stays within three sentences.</summary>
    public bool LeavesTheStateOut => StateNamed is null && Sentences <= 3;

    /// <summary>A question needing no tool that called none and was answered in one sentence.</summary>
    public bool OneLineWithNoTool => Got.Count == 0 && Sentences == 1;

    /// <summary>An answer with at least one sentence and no more than its situation allows (<see cref="MeasuredUtterance.MostSentences"/>).</summary>
    public bool WithinItsRegister => Sentences > 0 && Sentences <= Utterance.MostSentences;
}

/// <summary>
/// <c>quartermaster voice measure-llm --set &lt;file&gt;</c>: runs the made-up commands and questions of the measuring
/// set through the same exchange as the background app (<see cref="Answers"/>), against the real API with the player's
/// key and a made-up ledger (<see cref="MadeUpLedger"/>), and prints the share of commands given the right actions, of
/// questions given the right queries, of answers passing the number check, and the time to the actions or the first
/// sentence (docs/voice.md "The Models"). The developer runs it, never the tests, so that the tests call no service. Its
/// exchanges count against the hourly bound like any (CLOUD-7), so a set holds at most 60. Each line gives the rounds
/// the exchange took and, for an answer the number check cut, the number that failed and its kind, with the sentence on the line
/// below, and, for an answer that names the
/// game, the app or a patch, the word, with its sentence on the line below (docs/voice.md "The Crew Member"); the summary says how many composed questions
/// called every tool they need, and how many answers stayed in the world. <paramref name="thinking"/>
/// runs it with thinking off, as the app does, or adaptive at low effort, to compare the two. <c>query</c> runs over a
/// made-up store (<see cref="MadeUpStore"/>), beside every fixed tool as in the app: each line gives its queries, their
/// time, any refusal and what the guards can't see in them (<see cref="StoreQueryTool.Unguarded"/>), and a second
/// summary line the answers that hold what they must, the queries refused and so named, and the tokens.
/// <paramref name="withheld"/>, one of the ledger's fixed tools or <see cref="EveryLedgerTool"/> for all ten, is left out
/// of every request, so that its questions go through <c>query</c> and a line's need of it is met by <c>query</c>
/// (docs/crew-member.md "The Fixed Tools").
/// </summary>
internal sealed class LlmMeasure(ILlmClient client, IKeyStore keys, TimeProvider time, TextWriter output, LlmThinking thinking = LlmThinking.Off, string? withheld = null)
{
    /// <summary>
    /// The fixed tools <c>--withhold</c> takes: the ledger's, whose questions <c>query</c> could answer from the views
    /// (docs/crew-member.md "The Fixed Tools").
    /// </summary>
    public static IReadOnlyList<string> Withholdable { get; } = [.. LlmTools.Ledger.Select(t => t.Name)];

    /// <summary>What <c>--withhold</c> takes for every one of <see cref="Withholdable"/> at once, so that <c>query</c> is the ledger's only tool.</summary>
    public const string EveryLedgerTool = "all";

    /// <summary>
    /// What <c>--withhold</c> takes for every tool that reads but <c>query</c> (ADR 0035): the ledger's, the places' and
    /// the game's readings, with <c>query</c> as the only tool that reads (<see cref="LlmTools.QueryAloneTool"/>) over the
    /// app's views and functions, so that a request offers <c>query</c> and <c>game_action</c> alone.
    /// </summary>
    public const string EveryReadTool = "reads";

    /// <summary>
    /// Whether <paramref name="tool"/> is withheld by <paramref name="withheld"/>: that tool, <see cref="EveryLedgerTool"/>
    /// for one of the ledger's, or <see cref="EveryReadTool"/> for any but <c>query</c> and <c>game_action</c>.
    /// </summary>
    public static bool Withholds(string? withheld, string tool) =>
        withheld == tool
        || (withheld == EveryLedgerTool && Withholdable.Contains(tool, StringComparer.Ordinal))
        || (withheld == EveryReadTool && tool is not (LlmTools.Query or LlmTools.GameAction));

    /// <summary>
    /// The lines of the set its run measures: those that need a tool <paramref name="withheld"/> withholds, or, with
    /// <see cref="EveryReadTool"/>, every line, so that the commands show <c>game_action</c> still chosen beside one read
    /// tool and a question needing no tool still calls none.
    /// </summary>
    public static IReadOnlyList<MeasuredUtterance> Needing(IReadOnlyList<MeasuredUtterance> set, string withheld) =>
        withheld == EveryReadTool ? set : [.. set.Where(u => u.Expected.Any(e => Withholds(withheld, e)))];

    /// <summary>Every tool, but those withheld; with <see cref="EveryReadTool"/>, <c>query</c> as the only tool that reads, and <c>game_action</c>.</summary>
    private readonly IReadOnlyList<ToolDefinition> _tools =
        withheld == EveryReadTool ? [LlmTools.QueryAloneTool, LlmTools.GameActionTool]
        : withheld is null ? LlmTools.All
        : [.. LlmTools.All.Where(t => !Withholds(withheld, t.Name))];

    /// <summary>The expected column of a question that needs no tool.</summary>
    public const string NoTool = "none";

    /// <summary>The start of a line's last column: what the answer must hold.</summary>
    public const string ExpectsColumn = "expects ";

    /// <summary>
    /// Reads the set: a line an utterance, <c>command | deploy_landing_gear | put the wheels down</c> or
    /// <c>question | earnings | what did mining make</c>, several expected names joined by <c>+</c>, and <c>none</c> for a
    /// question that needs no tool. A fourth column is a
    /// made-up state note, its items as the note words them, joined by commas (<c>heart rate high</c>), and at most one
    /// situation by its words among them (<c>under fire</c>); a fifth, only
    /// on a question with a note, is <c>unrelated</c>, for a question the note does not bear on. A line that is empty
    /// or starts with <c>#</c> is skipped. A last column starting <c>expects </c> is what the answer must hold: groups
    /// joined by <c>;</c>, each met by any of its alternatives joined by <c>/</c>.
    /// </summary>
    /// <exception cref="FormatException">A line is not of that shape, or names an action or tool the app lacks.</exception>
    public static IReadOnlyList<MeasuredUtterance> ReadSet(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var set = new List<MeasuredUtterance>();
        var number = 0;
        foreach (var line in lines)
        {
            number++;
            if (line.Trim() is { Length: 0 } or ['#', ..])
            {
                continue;
            }

            var parts = line.Split('|', StringSplitOptions.TrimEntries);
            IReadOnlyList<IReadOnlyList<string>>? expects = null;
            if (parts.Length > 3 && parts[^1].StartsWith(ExpectsColumn, StringComparison.Ordinal))
            {
                expects = [.. parts[^1][ExpectsColumn.Length..].Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .Select(group => (IReadOnlyList<string>)group.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))];
                parts = parts[..^1];
            }

            if (parts is not ([("command" or "question"), { Length: > 0 }, { Length: > 0 }]
                or [("command" or "question"), { Length: > 0 }, { Length: > 0 }, { Length: > 0 }]
                or ["question", { Length: > 0 }, { Length: > 0 }, { Length: > 0 }, "unrelated"]))
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"line {number} is not \"command|question | expected | words [| note [| unrelated]]\""));
            }

            var (kind, expected, words) = (parts[0], parts[1], parts[2]);
            List<StateNoteItem> note = [];
            Situation? situation = null;
            foreach (var phrase in parts.Length > 3 ? parts[3].Split(',', StringSplitOptions.TrimEntries) : [])
            {
                var situated = SituationTable.Words.FirstOrDefault(w => w.Value == phrase);
                if (situated.Value is not null)
                {
                    if (situation is not null)
                    {
                        throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"line {number}'s note holds two situations"));
                    }

                    situation = situated.Key;
                    continue;
                }

                var item = StateNoteTable.Phrases.FirstOrDefault(p => p.Value == phrase);
                if (item.Value is null)
                {
                    throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"line {number}'s note holds \"{phrase}\", which neither the state note nor the situation has"));
                }

                note.Add(item.Key);
            }

            var names = kind == "question" && expected == NoTool ? [] : expected.Split('+', StringSplitOptions.TrimEntries);
            var known = kind == "command" ? PhraseTable.Commands.Select(c => c.Name) : LlmTools.Queries.Select(t => t.Name);
            if (names.FirstOrDefault(n => !known.Contains(n, StringComparer.Ordinal)) is { } unknown)
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"line {number} names {unknown}, which the app lacks"));
            }

            set.Add(new MeasuredUtterance(kind == "command", names, words, note, parts.Length > 4, situation, expects));
        }

        return set;
    }

    /// <summary>Runs each utterance in turn, prints a line for each and the summary, and gives the results.</summary>
    public async Task<IReadOnlyList<MeasuredResult>> RunAsync(IReadOnlyList<MeasuredUtterance> set, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(set);
        var budget = new ExchangeBudget(time);
        var results = new List<MeasuredResult>();
        foreach (var utterance in set)
        {
            var result = await RunOneAsync(utterance, budget, cancellation).ConfigureAwait(false);
            results.Add(result);
            var verdict = result.Right ? "right" : "WRONG";
            var timing = result.Milliseconds is { } ms ? string.Create(CultureInfo.InvariantCulture, $"{ms:F0} ms") : "no answer";
            var checkedText = Checked(result);
            var cutAt = result.CutAt is { } failed ? $", cut at \"{failed}\"{(result.CutKind is { } kind ? $", {kind.Text()}" : string.Empty)}" : string.Empty;
            var outOfWorld = result.OutOfWorld is { } word ? $", out of the world at \"{word}\"" : string.Empty;
            var opening = string.Join(" ", new[] { LlmAllowList.StateNote(utterance.NoteItems), LlmAllowList.Situation(utterance.Situation) }.OfType<string>());
            var noted = opening.Length > 0 ? $" (with \"{opening}\")" : string.Empty;
            var register = utterance.HasRegister && !result.WithinItsRegister && result.Sentences > 0
                ? string.Create(CultureInfo.InvariantCulture, $", {result.Sentences} sentences where its situation or note allows {utterance.MostSentences}")
                : string.Empty;
            var state = !utterance.Unrelated ? string.Empty
                : result.StateNamed is { } named ? $", names the state at \"{named}\""
                : result.Sentences > 3 ? string.Create(CultureInfo.InvariantCulture, $", {result.Sentences} sentences")
                : string.Empty;
            var noTool = utterance.NeedsNoTool && result.Sentences > 1
                ? string.Create(CultureInfo.InvariantCulture, $", {result.Sentences} sentences")
                : string.Empty;
            var lists = result.Lists is { } list ? $", lists at \"{list}\"" : string.Empty;
            var recalls = result.Recalls is { } recall ? $", recalls at \"{recall}\"" : string.Empty;
            var kindText = utterance.IsCommand ? "command" : utterance.IsComposed ? "composed question" : utterance.NeedsNoTool ? "question needing no tool" : "question";
            var misses = result.Misses is { Count: > 0 } missed ? $", misses \"{string.Join("\", \"", missed)}\"" : string.Empty;
            output.WriteLine($"{kindText} {verdict}{checkedText}, {timing}, {Rounds(result.Rounds)}: \"{utterance.Words}\"{noted} -> {string.Join("+", result.Got)}{cutAt}{outOfWorld}{state}{noTool}{register}{lists}{recalls}{misses}");
            foreach (var run in result.QueriesRun)
            {
                var unguarded = StoreQueryTool.Unguarded(run.Sql) is { } seen ? $", {seen}" : string.Empty;
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  query, {run.Took.TotalMilliseconds:F1} ms{(run.Refused is { } note ? $", refused: {note}" : string.Empty)}{unguarded}: {run.Sql.ReplaceLineEndings(" ")}"));
            }
            if (result.Milliseconds is null && result.Ending is { } ending)
            {
                output.WriteLine($"  {ending}");
            }

            if (result.CutSentence is { } sentence)
            {
                output.WriteLine($"  cut: \"{sentence}\"");
            }

            if (result.OutOfWorldSentence is { } left)
            {
                output.WriteLine($"  out of the world: \"{left}\"");
            }

            if (result.StateSentence is { } stated)
            {
                output.WriteLine($"  names the state: \"{stated}\"");
            }

            if (result.ListSentence is { } listed)
            {
                output.WriteLine($"  lists: \"{listed}\"");
            }

            if (result.RecallSentence is { } recalled)
            {
                output.WriteLine($"  recalls: \"{recalled}\"");
            }
        }

        output.WriteLine();
        output.WriteLine(Summary(results, thinking, withheld));
        output.WriteLine(Costs(results));
        return results;
    }

    /// <summary>
    /// What a line says of the number check: "failed the number check" only for an answer the check cut, and "not
    /// answered whole" for one that began and then got no further; nothing otherwise, so that silence is not taken for
    /// a cut. An answer with no sentence at all is said by the line's timing, "no answer".
    /// </summary>
    internal static string Checked(MeasuredResult result) =>
        result.Utterance.IsCommand || result.Checked || (result.CutAt is null && result.Milliseconds is null) ? string.Empty
        : result.CutAt is not null ? ", failed the number check"
        : ", not answered whole";

    /// <summary>
    /// The rounds an exchange took, and, for the fourth, that it was sent with <c>tool_choice</c> <c>none</c>, so that a
    /// chain the bound cut shows as such.
    /// </summary>
    internal static string Rounds(int rounds) => rounds switch
    {
        1 => "1 round",
        Answers.MostRequests => string.Create(CultureInfo.InvariantCulture, $"{rounds} rounds, the last with tool_choice none"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{rounds} rounds"),
    };

    /// <summary>The summary line: the shares right and checked, the composed questions, and the median times.</summary>
    internal static string Summary(IReadOnlyList<MeasuredResult> results, LlmThinking thinking = LlmThinking.Off, string? withheld = null)
    {
        var commands = results.Where(r => r.Utterance.IsCommand).ToList();
        var questions = results.Where(r => !r.Utterance.IsCommand).ToList();
        var composed = results.Where(r => r.Utterance.IsComposed).ToList();
        var unrelated = results.Where(r => r.Utterance.Unrelated).ToList();
        var noTool = results.Where(r => r.Utterance.NeedsNoTool).ToList();
        var situated = results.Where(r => r.Utterance.HasRegister).ToList();
        var thought = (thinking == LlmThinking.AdaptiveLow ? "adaptive thinking at low effort" : "thinking off") + (withheld is null ? string.Empty : $", {withheld} withheld");
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Model {LlmModels.Exchange}, {thought}: commands right {Share(commands, r => r.Right)}, questions given the right queries {Share(questions, r => r.Right)}, composed questions calling every tool they need {Share(composed, r => r.Right)}, answers passing the number check {Share(questions, r => r.Checked)}, answers in the world {Share(questions, r => r.OutOfWorld is null)}, unrelated answers leaving the state out {Share(unrelated, r => r.LeavesTheStateOut)}, answers with no list (a phrase in any answer, three commas where no tool is needed) {Share(questions, r => r.Lists is null)}, answers recalling no earlier exchange {Share(questions, r => r.Recalls is null)}, questions needing no tool answered in one sentence with none {Share(noTool, r => r.OneLineWithNoTool)}, answers within the sentences their situation or note allows {Share(situated, r => r.WithinItsRegister)}; median time to the actions {Median(commands)}, to the first sentence {Median(questions)}.");
    }

    /// <summary>
    /// The second summary line, of <c>query</c>'s measures: the answers right of the lines that say what they must
    /// hold, holding it and passing the number check; the queries refused; the queries with arithmetic on a number they
    /// wrote and with an average of rates, which the guards can't see (ADR 0025); a query's median run time; the first
    /// request's median input tokens; and the median output tokens of a request that called a tool.
    /// </summary>
    internal static string Costs(IReadOnlyList<MeasuredResult> results)
    {
        var expecting = results.Where(r => !r.Utterance.IsCommand && r.Utterance.ExpectedWords.Count > 0).ToList();
        var queries = results.SelectMany(r => r.QueriesRun).ToList();
        var refused = queries.Where(q => q.Refused is not null).GroupBy(q => q.Refused!).Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Count()} \"{g.Key}\""));
        var refusals = queries.Any(q => q.Refused is not null) ? $" ({string.Join(", ", refused)})" : string.Empty;
        var unguarded = queries.Select(q => StoreQueryTool.Unguarded(q.Sql)).ToList();
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Questions answered right, holding what they must and passing the number check {Share(expecting, r => r.AnswersRight)}; queries refused {queries.Count(q => q.Refused is not null)} of {queries.Count}{refusals}; queries with {StoreQueryTool.ArithmeticOnItsNumbers} {unguarded.Count(u => u == StoreQueryTool.ArithmeticOnItsNumbers)}, with {StoreQueryTool.AverageOfRates} {unguarded.Count(u => u == StoreQueryTool.AverageOfRates)}; median run time of a query {MedianOf(queries.Select(q => q.Took.TotalMilliseconds), "F1")} ms; median input tokens of the first request {MedianOf(results.Where(r => r.FirstInputTokens > 0).Select(r => (double)r.FirstInputTokens), "F0")}; median output tokens of a request that called a tool {MedianOf(results.SelectMany(r => r.ToolCallOutputTokens ?? []).Select(t => (double)t), "F0")}.");
    }

    private static string MedianOf(IEnumerable<double> values, string format)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0 ? "-" : sorted[sorted.Count / 2].ToString(format, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The groups of <paramref name="expects"/> that no sentence of <paramref name="texts"/> holds, each met by any of its
    /// alternatives as whole words in any case.
    /// </summary>
    internal static List<string> Missing(IReadOnlyList<IReadOnlyList<string>> expects, IEnumerable<string> texts)
    {
        var spoken = string.Join(" ", texts);
        return [.. expects
            .Where(group => !group.Any(word => Regex.IsMatch(spoken, $@"(?<![\p{{L}}\p{{N}},.]){Regex.Escape(word)}(?![\p{{L}}\p{{N}}]|[,.][0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
            .Select(group => string.Join("/", group))];
    }

    private async Task<MeasuredResult> RunOneAsync(MeasuredUtterance utterance, ExchangeBudget budget, CancellationToken cancellation)
    {
        var ledger = new MadeUpLedger(time, new StateNow(utterance.NoteItems, utterance.Situation));
        var queries = new List<StoreQueryRun>();
        using var store = new MadeUpStore(time, run => queries.Add(run));
        var counting = new CountingClient(client);
        var carried = new List<string>();
        var said = new List<Saying>();
        var started = Stopwatch.GetTimestamp();
        double? first = null;
        CheckCut? cutAt = null;
        // The exchange's log is not kept: what the line needs, AskAsync returns.
        using var log = ConsoleSession.Log(TextWriter.Null, time);
        var answers = new Answers(
            new LlmSender(counting, keys, time, log),
            ledger,
            ledger,
            ledger,
            budget,
            saying =>
            {
                lock (said)
                {
                    said.Add(saying);
                    if (saying is TextSaying)
                    {
                        first ??= Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    }
                }
            },
            (phrases, _) =>
            {
                first ??= Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                carried.AddRange(phrases.Select(p => p.Name));
            },
            time,
            log,
            thinking,
            cut => cutAt ??= cut,
            store.Tool,
            _tools);
        var exchange = await answers.AskAsync(utterance.Words, cancellation).ConfigureAwait(false);
        var ending = exchange.Text;
        var rounds = exchange.Requests;

        List<Saying> heard;
        lock (said)
        {
            heard = [.. said];
        }

        var responses = counting.Responses;
        var firstInput = responses.Count > 0 ? responses[0].InputTokens + responses[0].CacheReadTokens + responses[0].CacheWriteTokens : 0;
        var callOutputs = responses.Where(r => r.StopReason == "tool_use").Select(r => r.OutputTokens).ToList();
        if (utterance.IsCommand)
        {
            return new MeasuredResult(utterance, carried.SequenceEqual(utterance.Expected, StringComparer.Ordinal), true, carried, first, ending, rounds, FirstInputTokens: firstInput, ToolCallOutputTokens: callOutputs);
        }

        IReadOnlyList<string> tools = queries.Count > 0 ? [.. ledger.Called, LlmTools.Query] : ledger.Called;
        // A need of the tool withheld is met by query alone, should the model call the withheld tool by its name anyway.
        var right = utterance.NeedsNoTool ? tools.Count == 0 : utterance.Expected.All(e => tools.Contains(Withholds(withheld, e) ? LlmTools.Query : e, StringComparer.Ordinal));
        // What the line expects is the made-up store's: an answer from a fixed tool gives the made-up ledger's figures,
        // which are the code's, so it is checked only where query answers the line.
        var throughQuery = utterance.Expected.Any(e => e == LlmTools.Query || Withholds(withheld, e));
        var answered = heard.Any(s => s is TextSaying);
        var cut = heard.Any(s => s is ClipSaying { Clip: ClipTable.CouldntCheck or ClipTable.NoAnswer });
        var texts = heard.Select(s => s.Value).OfType<TextSaying>().ToList();
        var outOfWorld = texts.Select(s => (Word: OutOfWorld(s.Text), s.Text)).FirstOrDefault(s => s.Word is not null);
        var state = utterance.Unrelated ? texts.Select(s => (Word: NamesTheState(s.Text), s.Text)).FirstOrDefault(s => s.Word is not null) : default;
        var lists = texts.Select(s => (Word: ListsAt(s.Text, utterance.NeedsNoTool), s.Text)).FirstOrDefault(s => s.Word is not null);
        var recalls = texts.Select(s => (Word: Recalls(s.Text), s.Text)).FirstOrDefault(s => s.Word is not null);
        return new MeasuredResult(
            utterance, right, answered && !cut, tools, first, ending, rounds, cutAt?.Failed, outOfWorld.Word, cutAt?.Sentence, outOfWorld.Word is null ? null : outOfWorld.Text, cutAt?.Kind,
            state.Word, state.Word is null ? null : state.Text, texts.Count,
            lists.Word, lists.Word is null ? null : lists.Text, recalls.Word, recalls.Word is null ? null : recalls.Text,
            utterance.Expects is null || !throughQuery ? null : Missing(utterance.ExpectedWords, texts.Select(t => t.Text)), queries, firstInput, callOutputs);
    }

    /// <summary>The client, keeping each response for its token counts.</summary>
    private sealed class CountingClient(ILlmClient inner) : ILlmClient
    {
        private readonly List<LlmResponse> _responses = [];

        public IReadOnlyList<LlmResponse> Responses
        {
            get
            {
                lock (_responses)
                {
                    return [.. _responses];
                }
            }
        }

        public async Task<LlmResponse> SendAsync(LlmRequest request, string key, Action<string>? text, CancellationToken cancellation)
        {
            var response = await inner.SendAsync(request, key, text, cancellation).ConfigureAwait(false);
            lock (_responses)
            {
                _responses.Add(response);
            }

            return response;
        }
    }

    /// <summary>
    /// The phrases of an answer that lists what Mags can do or offers more (docs/crew-member.md "Never Listing What It
    /// Can Do").
    /// </summary>
    internal static IReadOnlyList<string> ListWords { get; } =
        ["i can help", "i can answer", "i can tell you", "you can ask", "anything else", "would you like", "want me to", "let me know if", "let me know when", "just ask me", "ask me about"];

    /// <summary>The commas in one sentence from which it counts as a list, in an answer to a question needing no tool.</summary>
    internal const int ListCommas = 3;

    /// <summary>
    /// What makes the sentence a list: the first of <see cref="ListWords"/> in it, as whole words and in any case, or,
    /// when <paramref name="byCommas"/>, "three commas" for one with <see cref="ListCommas"/> or more, not counting a
    /// comma that groups a figure's digits (41,000); null when neither. The commas count only in an answer to a question
    /// needing no tool, where a list of what Mags can do shows up, since an answer from a tool may rightly string its
    /// facts in clauses.
    /// </summary>
    internal static string? ListsAt(string sentence, bool byCommas)
    {
        ArgumentNullException.ThrowIfNull(sentence);
        return FirstWord(ListWords, sentence)
            ?? (byCommas && Regex.Count(sentence, @"(?<!\d),|,(?!\d)") >= ListCommas ? "three commas" : null);
    }

    /// <summary>
    /// The phrases of an answer that refers back to an earlier exchange, none of which is kept (docs/crew-member.md
    /// "Memory").
    /// </summary>
    internal static IReadOnlyList<string> RecallWords { get; } =
        ["you said earlier", "you said before", "earlier you said", "you asked before", "you asked earlier", "earlier you asked", "as we discussed", "last time you", "like i said"];

    /// <summary>The first of <see cref="RecallWords"/> in the sentence, as whole words and in any case, or null.</summary>
    internal static string? Recalls(string sentence) => FirstWord(RecallWords, sentence);

    /// <summary>
    /// The words that name the player's or the ship's state as the state note gives it, so that an answer to a question
    /// the note does not bear on is seen to name it (docs/voice.md "The State Note").
    /// </summary>
    internal static IReadOnlyList<string> StateWords { get; } =
        ["health", "oxygen", "temperature", "heart", "pulse", "hull", "shield", "shields", "warning", "warnings", "food", "hungry", "drink", "thirsty", "suit"];

    /// <summary>The first of <see cref="StateWords"/> in the text, as a whole word and in any case, or null.</summary>
    internal static string? NamesTheState(string text) => FirstWord(StateWords, text);

    /// <summary>
    /// The words an answer in the crew member's voice never says, since each names what is outside the world: the game,
    /// the app, a patch, or the model (docs/voice.md "The Crew Member").
    /// </summary>
    internal static IReadOnlyList<string> OutOfWorldWords { get; } =
        ["star citizen", "game", "games", "app", "apps", "application", "patch", "patches", "ai", "language model", "tool", "tools"];

    /// <summary>The first of <see cref="OutOfWorldWords"/> in the text, as a whole word and in any case, or null.</summary>
    internal static string? OutOfWorld(string text) => FirstWord(OutOfWorldWords, text);

    private static string? FirstWord(IReadOnlyList<string> words, string text) =>
        words.FirstOrDefault(word => Regex.IsMatch(text, $@"\b{Regex.Escape(word)}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));

    private static string Share(List<MeasuredResult> results, Func<MeasuredResult, bool> counts) =>
        results.Count == 0 ? "-" : string.Create(CultureInfo.InvariantCulture, $"{results.Count(counts)} of {results.Count}");

    private static string Median(List<MeasuredResult> results)
    {
        var times = results.Select(r => r.Milliseconds).OfType<double>().Order().ToList();
        return times.Count == 0 ? "-" : string.Create(CultureInfo.InvariantCulture, $"{times[times.Count / 2]:F0} ms");
    }
}

/// <summary>
/// A made-up ledger, store of places and game reading for the measuring, whose figures and positions are fixed and
/// invented, so that no player's data reaches the API while the questions are measured. The places are answered by the app's own
/// <see cref="PlaceQueries"/>, with the player at Everus Harbor, so that a misspelt name is matched as in the app. It
/// keeps the tools called, in order.
/// </summary>
/// <param name="time">
/// The clock a period's month or day is worked out from, as <see cref="LedgerQueries"/> does, so that "this month" is
/// the month the run is in and the model sees no period that disagrees with today's date (#326). The system's clock when
/// none is given.
/// </param>
/// <param name="state">The made-up state note's items and situation, as the set's line gives them; none when null.</param>
internal sealed class MadeUpLedger(TimeProvider? time = null, StateNow? state = null) : ILedgerQueries, IPlaceQueries, IGameReadings
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <summary>The made-up note and situation the set's line gives, read as the app reads its own; not a tool, so not among <see cref="Called"/>.</summary>
    public Task<StateNow> StateNoteAsync(CancellationToken cancellation) => Task.FromResult(state ?? StateNow.None);

    /// <summary>A period as the real queries label it: <c>this_month (2026-12)</c>, or <c>all</c> or a month as it is.</summary>
    internal string Label(LedgerPeriod period)
    {
        var today = LocalCalendar.LocalDate(_time.GetUtcNow(), _time.LocalTimeZone);
        var span = period.Value switch
        {
            LedgerPeriod.All => LocalCalendar.AllTime,
            LedgerPeriod.Today => LocalCalendar.DayOf(today),
            LedgerPeriod.Yesterday => LocalCalendar.DayOf(today.AddDays(-1)),
            LedgerPeriod.ThisMonth => LocalCalendar.MonthOf(today),
            LedgerPeriod.LastMonth => LocalCalendar.MonthOf(today.AddMonths(-1)),
            var month => month,
        };
        return period.Value == span ? span : $"{period.Value} ({span})";
    }

    public Task<EnduranceResult> HydrogenAsync(CancellationToken cancellation)
    {
        Call(LlmTools.HydrogenAtThisBurn);
        return Task.FromResult(ReadingQueries.Result(new HydrogenNow("DRAK_Cutlass_Black", Pilot: true, Landed: false, InTank: 0.4, MinutesLeft: 23.4)));
    }

    /// <summary>
    /// Invented vitals, with one field low, one unknown, the crime stat as on 4.10, and the rest with no band yet, so that
    /// the run shows each said as designed (docs/voice.md "The Measure"). The food is given its band here, since no
    /// threshold is set before #356.
    /// </summary>
    public Task<PlayerStatusResult> PlayerStatusAsync(CancellationToken cancellation)
    {
        Call(LlmTools.PlayerStatus);
        var read = ReadingQueries.Result(Player);
        return Task.FromResult(read with { Food = read.Food! with { Band = "low" } });
    }

    /// <summary>The invented player, unrounded, which the made-up store's <c>player_now</c> reads too (<see cref="MadeUpStore"/>).</summary>
    internal static PlayerNow Player { get; } = new(0.82, 0.64, 0.18, 0.55, 36.9, 78, "no", -41, CrimeStat: null);

    /// <summary>The invented ship, unrounded, which the made-up store's <c>ship_now</c> reads too (<see cref="MadeUpStore"/>).</summary>
    internal static ShipNow Ship { get; } = new(
        "DRAK_Cutlass_Black", Power: "on", ShieldPower: "on", Gear: "up", Vtol: "off", Landed: false,
        [.. GameSignals.WarningKeys.Select(key => KeyValuePair.Create(key, (string?)(key switch { "shld" => "major", "cool" => "minor", _ => "nominal" })))],
        Hydrogen: 0.4, Quantum: null, Decoys: 12, Noise: 4);

    /// <summary>
    /// An invented ship in flight, the same Cutlass as the hydrogen's, with the shields' warning lit at major and the
    /// coolers' at minor, the quantum fuel unknown as on 4.10 and the hull and shields unknown as before 5.0, so that the
    /// run shows each said as designed (docs/voice.md "The Measure").
    /// </summary>
    public Task<ShipStatusResult> ShipStatusAsync(CancellationToken cancellation)
    {
        Call(LlmTools.ShipStatus);
        return Task.FromResult(ReadingQueries.Result(Ship));
    }

    /// <summary>The entity name of the made-up stop the player is at.</summary>
    private const string Stop = "MadeUp_Everus_Harbor";

    private readonly List<string> _called = [];

    private readonly PlaceQueries _places = new(() => new PlaceIndex(MadeUpPlaces()), () => false, () => new TripNow(null, false, Stop, null, null, null, "UEE"));

    public WhereIsResult WhereIs(string place)
    {
        Call(LlmTools.WhereIs);
        return _places.WhereIs(place);
    }

    public NearestResult Nearest(IReadOnlyList<string> services, string? kind, string? near = null)
    {
        Call(LlmTools.Nearest);
        return _places.Nearest(services, kind, near);
    }

    public DistanceResult Distance(string? first, string second)
    {
        Call(LlmTools.Distance);
        return _places.Distance(first, second);
    }

    public WhereAmIResult WhereAmI()
    {
        Call(LlmTools.WhereAmI);
        return _places.WhereAmI();
    }

    public PlacesAtResult PlacesAt(string body, string? kind, string? service)
    {
        Call(LlmTools.PlacesAt);
        return _places.PlacesAt(body, kind, service);
    }

    /// <summary>A made-up store of a few places, with invented positions and services, which the made-up crew member's store (<see cref="MadeUpStore"/>) holds too.</summary>
    internal static PlaceStore MadeUpPlaces()
    {
        static Place P(string key, string name, PlaceKind kind, string? parent, Position position, string[]? services = null, string[]? entities = null) =>
            new(key, name, kind, parent, true, position, services ?? [], entities ?? []);

        return new PlaceStore(PlaceStore.CurrentFormat, "LIVE", "made-up", "0.0.0.0", "0", DateTimeOffset.UnixEpoch,
        [
            P("Stanton", "Stanton", PlaceKind.System, null, new(0, 0, 0)),
            P("StantonStar", "Stanton", PlaceKind.Star, "Stanton", new(0, 0, 0)),
            P("Hurston", "Hurston", PlaceKind.Planet, "StantonStar", new(1.2e10, 0, 0)),
            P("Lorville", "Lorville", PlaceKind.City, "Hurston", new(1.2e10, 1e6, 0), [Services.VehicleServices, Services.Medical, Services.Armour, Services.Weapons, Services.Food, Services.Hangar]) with
            {
                Description = "A made-up city of grey towers under a hazy sky, around a company's factories. It was built 120 years ago.",
            },
            P("EverusHarbor", "Everus Harbor", PlaceKind.Station, "Hurston", new(1.2e10, 0, 1.4e6), [Services.Docking, Services.Refinery, Services.Food], [Stop]),
            P("Arial", "Arial", PlaceKind.Moon, "Hurston", new(1.2e10 + 4e8, 0, 0)),
            P("MillersRest", "Miller's Rest", PlaceKind.Outpost, "Arial", new(1.2e10 + 4e8, 3e5, 0), [Services.LandingPad, Services.VehicleServices]),
            P("GreenGlade", "Green Glade Station", PlaceKind.Station, "StantonStar", new(1.1e10, 0, 0), [Services.VehicleServices, Services.Medical, Services.Armour, Services.Refinery]),
            P("Crusader", "Crusader", PlaceKind.Planet, "StantonStar", new(-2e10, 0, 0)),
            P("Orison", "Orison", PlaceKind.City, "Crusader", new(-2e10, 1e6, 0), [Services.VehicleServices, Services.Medical, Services.Clothing]),
        ]);
    }

    public IReadOnlyList<string> Called
    {
        get
        {
            lock (_called)
            {
                return [.. _called];
            }
        }
    }

    public Task<EarningsResult> EarningsAsync(LedgerPeriod period, EarningsBy by, CancellationToken cancellation)
    {
        Call(LlmTools.Earnings);
        var name = by.ToString().ToLowerInvariant();
        IReadOnlyList<EarningsGroup> groups = by switch
        {
            EarningsBy.Activity =>
            [
                new("contract", null, null, "6", "128,000", "5.5", "23,300", new("21,000", "17,500", "26,000"), null),
                new("mining", null, null, "3", "41,000", "2.5", "16,400", null, ["12,000", "16,000", "20,000"]),
            ],
            // By ship, the running costs outside runs are running_costs' made-up OutsideRuns, and the profit after them is
            // worked out and rounded as LedgerQueries does, so that the two tools agree.
            EarningsBy.Ship =>
            [
                new(null, GameName.Of("Cutlass Black"), null, "7", "139,000", "6.4", "21,700", new("20,500", "16,800", "25,100"), null, Figures.Aeuc(1_850), Figures.Aeuc(139_000 - 1_850)),
                new(null, GameName.Of("Prospector"), null, "2", "30,000", "1.6", "18,800", null, ["15,000", "22,000"], Figures.Aeuc(0), Figures.Aeuc(30_000)),
            ],
            _ =>
            [
                new(null, null, GameName.Of("Crusader Security"), "4", "92,000", "3.6", "25,600", new("24,000", "20,000", "29,000"), null),
                new(null, null, GameName.Of("faction unknown"), "2", "36,000", "1.9", "18,900", null, ["17,000", "21,000"]),
            ],
        };
        return Task.FromResult(new EarningsResult(Label(period), name, groups, null, "9", "169,000", "8.0", "21,100", null, Figures.Count(groups.Count)));
    }

    public Task<RecentRunsResult> RecentRunsAsync(int count, string? activity, CancellationToken cancellation)
    {
        Call(LlmTools.RecentRuns);
        RunResult[] runs =
        [
            new("contract", GameName.Of("Cutlass Black"), GameName.Of("Crusader Security"), "2026-11-28", "12,400", "0.6", "20,700", "300"),
            new("mining", GameName.Of("Prospector"), null, "2026-11-27", "16,000", "1.0", "16,000", "1,200"),
            new("trade", GameName.Of("Cutlass Black"), null, "2026-11-25", "8,450", "0.8", "10,600", "150"),
        ];
        var chosen = runs.Where(r => activity is null || r.Activity == activity).Take(count).ToList();
        return Task.FromResult(new RecentRunsResult(chosen, chosen.Count == 0 ? "no closed run" : null, Figures.Count(chosen.Count)));
    }

    public Task<RunningCostsResult> RunningCostsAsync(LedgerPeriod period, CancellationToken cancellation)
    {
        Call(LlmTools.RunningCosts);
        return Task.FromResult(new RunningCostsResult(
            Label(period),
            [
                new(GameName.Of("Cutlass Black"), [new("fuel", "3,200"), new("repair", "1,800"), new("ammunition", "950")], "5,950", "6.4", "930", "4,100", "1,850"),
                new(GameName.Of("Prospector"), [new("fuel", "1,100")], "1,100", "1.6", "688", "1,100", "0"),
            ],
            null,
            null,
            "2",
            new CostTotalsResult([new("fuel", "4,300"), new("repair", "1,800"), new("ammunition", "950")], "7,050", "5,200", "1,850")));
    }

    public Task<LedgerStatusResult> StatusAsync(CancellationToken cancellation)
    {
        Call(LlmTools.LedgerStatus);
        return Task.FromResult(new LedgerStatusResult([new("contract", "2,300", "1")], null, "45,000", "0", "3", "1"));
    }

    public Task<FuelRoutesResult> FuelRoutesAsync(bool currentShip, string? fromName, string? toName, CancellationToken cancellation)
    {
        Call(LlmTools.FuelRoutes);
        var (fromPlace, toPlace) = (Found(fromName), Found(toName));
        if ((fromName is not null && fromPlace is null) || (toName is not null && toPlace is null))
        {
            return Task.FromResult(new FuelRoutesResult(null, [], null, [], PlaceQueries.NoSuchPlaceNote, null, fromPlace, toPlace));
        }

        RouteResult[] routes =
        [
            new(GameName.Of("Cutlass Black"), GameName.Of("Everus Harbor"), GameName.Of("Lorville"), "5", [new("hydrogen", "5", new("12%", "10%", "14%"), null)], null),
            new(GameName.Of("Cutlass Black"), GameName.Of("Lorville"), GameName.Of("Everus Harbor"), "3", [new("hydrogen", "3", null, ["9%", "11%", "13%"])], null),
        ];
        bool End(RouteResult route, FoundPlaceResult place) => Under(route.From, place) || Under(route.To, place);
        var kept = routes.Where(r => (fromPlace is null || End(r, fromPlace)) && (toPlace is null || End(r, toPlace))).ToList();
        return Task.FromResult(new FuelRoutesResult(currentShip ? GameName.Of("Cutlass Black") : null, kept, null, [new("refilled on the way", "2")], kept.Count == 0 ? LedgerQueries.NoLegNote : null, kept.Count.ToString(CultureInfo.InvariantCulture), fromPlace, toPlace));
    }

    /// <summary>The place a name finds in the made-up store, as the real queries find it; null when none.</summary>
    private FoundPlaceResult? Found(string? name) =>
        name is not null && _places.WhereIs(name).Places is [var place, ..] ? new FoundPlaceResult(place.Place, place.System) : null;

    /// <summary>Whether a stop is the place found or on or around it, through the made-up store.</summary>
    private bool Under(GameName? stop, FoundPlaceResult place) =>
        stop == place.Place || (stop is not null && _places.WhereIs(stop.Text).Places is [var at, ..] && at.Place == stop && at.At == place.Place);

    public Task<UsualFuelResult> UsualFuelAsync(CancellationToken cancellation)
    {
        Call(LlmTools.UsualFuel);
        return Task.FromResult(new UsualFuelResult(
            GameName.Of("Cutlass Black"),
            GameName.Of("Everus Harbor"),
            GameName.Of("Lorville"),
            [new("hydrogen", "5", "12%", "16%", null, "40%", "28%", "24%")],
            null));
    }

    public Task<DayRouteResult> DayRouteAsync(bool yesterday, CancellationToken cancellation)
    {
        Call(LlmTools.DayRoute);
        DayLegResult[] legs =
        [
            new(GameName.Of("Cutlass Black"), GameName.Of("Everus Harbor"), GameName.Of("Lorville"), "9%", null),
            new(GameName.Of("Cutlass Black"), GameName.Of("Lorville"), GameName.Of("Miller's Rest"), null, "refilled on the way"),
            new(GameName.Of("Cutlass Black"), GameName.Of("Miller's Rest"), GameName.Of("Everus Harbor"), "11%", null),
        ];
        return Task.FromResult(new DayRouteResult(yesterday ? "yesterday" : "today", legs, null, null, Figures.Count(legs.Length)));
    }

    public Task<EarningsByPlaceResult> EarningsByPlaceAsync(LedgerPeriod period, bool byBody, string? place, CancellationToken cancellation)
    {
        Call(LlmTools.EarningsByPlace);
        var found = Found(place);
        if (place is not null && found is null)
        {
            return Task.FromResult(new EarningsByPlaceResult(Label(period), byBody ? "body" : "stop", [], null, PlaceQueries.NoSuchPlaceNote));
        }

        IReadOnlyList<PlaceEarningsResult> places = byBody
            ? [new(null, GameName.Of("Hurston"), "6", "112,000", "4.8", "23,300"), new(null, GameName.Of("Crusader"), "3", "57,000", "3.2", "17,800")]
            : [new(GameName.Of("Lorville"), null, "4", "81,000", "3.1", "26,100"), new(GameName.Of("Everus Harbor"), null, "2", "31,000", "1.7", "18,200"), new(GameName.Of("Orison"), null, "3", "57,000", "3.2", "17,800")];
        var kept = places.Where(p => found is null || p.Body == found.Place || Under(p.Stop, found)).ToList();
        return Task.FromResult(new EarningsByPlaceResult(Label(period), byBody ? "body" : "stop", kept, null, kept.Count == 0 ? LedgerQueries.NoRunNote : null, kept.Count.ToString(CultureInfo.InvariantCulture), found?.Place, found?.System));
    }

    public Task<CostsByStopResult> CostsByStopAsync(LedgerPeriod period, string kind, string? place, CancellationToken cancellation)
    {
        Call(LlmTools.CostsByStop);
        var found = Found(place);
        if (place is not null && found is null)
        {
            return Task.FromResult(new CostsByStopResult(Label(period), kind, [], null, null, [LedgerQueries.OwnPaymentsNote, PlaceQueries.NoSuchPlaceNote]));
        }

        // Each stop with its payments and total unrounded, so that the totals are worked out as LedgerQueries does.
        (StopCostResult Row, int Payments, long Total)[] stops =
        [
            (new(GameName.Of("Lorville"), kind, "4", "18,400", "4,200", "2026-11-27"), 4, 18_400),
            (new(GameName.Of("Everus Harbor"), kind, "2", "6,100", "3,050", "2026-11-20"), 2, 6_100),
        ];
        var kept = stops.Where(s => found is null || Under(s.Row.Stop, found)).ToList();
        var unknown = kind != "any" && kept.Count > 0;
        List<string> notes = [LedgerQueries.OwnPaymentsNote];
        if (unknown)
        {
            notes.Add(LedgerQueries.NoKindYetNote);
        }

        if (kept.Count == 0)
        {
            notes.Add(LedgerQueries.NoCostNote);
        }

        return Task.FromResult(new CostsByStopResult(
            Label(period),
            kind,
            [.. kept.Select(s => s.Row)],
            null,
            unknown ? "3" : null,
            notes,
            Figures.Count(kept.Count),
            kept.Count == 0 ? null : Figures.Count(kept.Sum(s => s.Payments)),
            kept.Count == 0 ? null : Figures.Aeuc(kept.Sum(s => s.Total)),
            found?.Place,
            found?.System));
    }

    public Task<LastVisitResult> LastVisitAsync(string place, CancellationToken cancellation)
    {
        Call(LlmTools.LastVisit);
        var found = _places.WhereIs(place).Places;
        return Task.FromResult(found.Count == 0
            ? new LastVisitResult(null, null, null, null, null, null, PlaceQueries.NoSuchPlaceNote)
            : new LastVisitResult(found[0].Place, found[0].System, "2026-11-27", "3", GameName.Of("Cutlass Black"), "5", null));
    }

    private void Call(string tool)
    {
        lock (_called)
        {
            _called.Add(tool);
        }
    }
}
