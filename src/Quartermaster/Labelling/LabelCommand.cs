using System.CommandLine;
using System.Globalization;
using Quartermaster.App;
using Quartermaster.Ledger;
using Quartermaster.Reports;

namespace Quartermaster.Labelling;

/// <summary>
/// <c>Quartermaster.exe label [--keep-open]</c>: asks about each kind of entry the rules can't place, one kind at a
/// time, and appends each answer to the ledger as a <c>label</c> record as soon as it is given (docs/ledger.md "The
/// Question", docs/app.md "The Console Commands"). A label is never a change to a raw event (DATA-10): the runs
/// and the report are worked out again from the raw events and the labels at the next load.
/// </summary>
internal static class LabelCommand
{
    public const string Name = "label";

    /// <summary>The longest time between two running costs for them to be charges of one stop.</summary>
    private static readonly TimeSpan SameStop = TimeSpan.FromMinutes(10);

    public static Command Create()
    {
        var keepOpen = new Option<bool>(ReportCommand.KeepOpen) { Description = "Wait for Enter before the command exits, so that a window opened for it stays." };
        var command = new Command(Name, "Answer what each kind of entry the app can't place is, so that the report places it. Each kind is asked about once.")
        {
            keepOpen,
        };
        command.SetAction(async (parse, cancellation) =>
        {
            ConsoleWindow.Ensure();
            var exit = await RunAsync(Path.Combine(AppFolder.Path, LedgerFile.FileName), Console.In, Console.Out, Console.Error, TimeProvider.System, TimeZoneInfo.Local, cancellation);
            if (parse.GetValue(keepOpen))
            {
                Console.Out.WriteLine();
                Console.Out.WriteLine("Press Enter to close this window.");
                Console.In.ReadLine();
            }

            return exit;
        });
        return command;
    }

    /// <summary>What a player can answer, in the order the questions list them.</summary>
    private sealed record Answer(string Text, string Place, string? Activity = null, string? Part = null, string? Cost = null);

    private static readonly Answer[] Credits =
    [
        new("the earning of a contract, its reward", LabelPlaces.Run, Activities.Contract, RunParts.Earning),
        new("the earning of trade, a sale", LabelPlaces.Run, Activities.Trade, RunParts.Earning),
        new("the earning of mining, a sale of ore", LabelPlaces.Run, Activities.Mining, RunParts.Earning),
        new("the earning of salvage, a sale", LabelPlaces.Run, Activities.Salvage, RunParts.Earning),
        new("income kept apart, no activity's earning", LabelPlaces.Apart),
    ];

    private static readonly Answer[] Debits =
    [
        new("a cost of a contract", LabelPlaces.Run, Activities.Contract, RunParts.Cost),
        new("a cost of trade, a purchase of cargo", LabelPlaces.Run, Activities.Trade, RunParts.Cost),
        new("a cost of mining, a purchase for mining", LabelPlaces.Run, Activities.Mining, RunParts.Cost),
        new("the refinery's fee, for mining", LabelPlaces.Run, Activities.Mining, RunParts.Refining),
        new("a cost of salvage, a purchase for salvage", LabelPlaces.Run, Activities.Salvage, RunParts.Cost),
        new("a running cost of the ship: fuel", LabelPlaces.Running, Cost: RunningCosts.Fuel),
        new("a running cost of the ship: ammunition", LabelPlaces.Running, Cost: RunningCosts.Ammunition),
        new("a running cost of the ship: repair", LabelPlaces.Running, Cost: RunningCosts.Repair),
        new("a running cost of the ship, of a kind not yet known", LabelPlaces.Running, Cost: RunningCosts.Unknown),
        new("spending kept apart, no activity's cost", LabelPlaces.Apart),
    ];

    private static readonly Answer[] RunningKinds =
    [
        new("fuel", LabelPlaces.Running, Cost: RunningCosts.Fuel),
        new("ammunition", LabelPlaces.Running, Cost: RunningCosts.Ammunition),
        new("repair", LabelPlaces.Running, Cost: RunningCosts.Repair),
    ];

    /// <summary>The player's reply to a question.</summary>
    private enum Reply
    {
        Chosen,
        Skip,
        Quit,
    }

    /// <summary>
    /// Asks about each kind of unplaced entry, then about the running costs of unknown kind. Exits 0 when it was
    /// asked what it could be, even if the player quit or skipped, and 1 when the ledger can't be read or written.
    /// </summary>
    internal static async Task<int> RunAsync(
        string ledgerPath,
        TextReader input,
        TextWriter output,
        TextWriter error,
        TimeProvider time,
        TimeZoneInfo local,
        CancellationToken cancellationToken)
    {
        var session = new Dialogue(ledgerPath, input, output, time, local, cancellationToken);
        try
        {
            var loaded = await LedgerFile.ReadAsync(ledgerPath, Task.Delay, cancellationToken);
            session.Records.AddRange(loaded.Records);
            if (loaded.SetAside > 0)
            {
                output.WriteLine($"{loaded.SetAside.ToString(CultureInfo.InvariantCulture)} records could not be read and were set aside.");
            }

            await session.AskAsync();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"Cannot use the ledger: {ConsoleText.Clean(e.Message)}");
            return 1;
        }

        output.WriteLine();
        output.WriteLine(session.Saved == 0 ? "No answer saved." : $"{Plural(session.Saved, "answer")} saved. `quartermaster report` shows the runs again with them.");
        return 0;
    }

    private static string Plural(int count, string noun, string? many = null) =>
        $"{count.ToString(CultureInfo.InvariantCulture)} {(count == 1 ? noun : many ?? noun + "s")}";

    /// <summary>One run of the command: the records read, and the questions and answers.</summary>
    private sealed class Dialogue(
        string path,
        TextReader input,
        TextWriter output,
        TimeProvider time,
        TimeZoneInfo local,
        CancellationToken cancellationToken)
    {
        private bool _quit;

        public List<LedgerRecord> Records { get; } = [];

        public int Saved { get; private set; }

        public async Task AskAsync()
        {
            var set = LedgerRuns.Derive(Records);
            if (set.Unplaced.Count > 0)
            {
                // The one with the most entries first.
                var kinds = set.Unplaced
                    .GroupBy(placed => EntryKind.Of(placed.Entry))
                    .OrderByDescending(group => group.Count())
                    .ThenBy(group => group.Min(placed => placed.Entry.Time))
                    .ToList();
                output.WriteLine($"Waiting for a label: {Plural(set.Unplaced.Count, "entry", "entries")} in {Plural(kinds.Count, "kind")}. Answer with a number, `s` to skip, or `q` to stop.");
                for (var index = 0; index < kinds.Count && !_quit; index++)
                {
                    await AskKindAsync(index + 1, kinds.Count, kinds[index].Key, [.. kinds[index].OrderBy(placed => placed.Entry.Time).Select(placed => placed.Entry)]);
                }
            }

            if (!_quit)
            {
                await AskRunningCostsAsync();
            }

            if (set.Unplaced.Count == 0 && Saved == 0 && !_quit && !HasUnknownRunningCosts())
            {
                output.WriteLine("Nothing waits for a label.");
            }
        }

        private async Task AskKindAsync(int number, int count, EntryKind kind, IReadOnlyList<LedgerEntry> entries)
        {
            output.WriteLine();
            output.WriteLine($"Kind {number.ToString(CultureInfo.InvariantCulture)} of {count.ToString(CultureInfo.InvariantCulture)}: {LabelCommand.Describe(kind)}. {Plural(entries.Count, "entry", "entries")}:");
            foreach (var entry in entries)
            {
                output.WriteLine("  " + Describe(entry));
            }

            var answers = kind.Credit ? Credits : Debits;
            if (entries.Count > 1)
            {
                var (reply, choice) = await ChooseAsync("Are these all one thing?", ["yes", "no, ask about each"]);
                if (reply != Reply.Chosen)
                {
                    return;
                }

                if (choice == 1)
                {
                    foreach (var entry in entries)
                    {
                        output.WriteLine($"  {Describe(entry)}");
                        if (await AskEntryAsync(entry, answers))
                        {
                            return;
                        }
                    }

                    return;
                }
            }

            var (answer, picked) = await ChooseAsync(entries.Count > 1 ? "What are they?" : "What is it?", [.. answers.Select(answer => answer.Text)]);
            if (answer == Reply.Chosen)
            {
                await SaveAsync(Label(LabelFor.Kind, answers[picked], kind: kind));
            }
        }

        /// <summary>Asks about one entry; true when the player chose to stop.</summary>
        private async Task<bool> AskEntryAsync(LedgerEntry entry, Answer[] answers)
        {
            var (reply, picked) = await ChooseAsync("What is it?", [.. answers.Select(answer => answer.Text)]);
            if (reply == Reply.Chosen)
            {
                await SaveAsync(Label(LabelFor.Entry, answers[picked], entry: entry));
            }

            return reply == Reply.Quit;
        }

        private bool HasUnknownRunningCosts() =>
            LedgerRuns.Derive(Records).RunningCosts.Any(cost => cost.CostKind == RunningCosts.Unknown);

        /// <summary>
        /// The running costs of unknown kind, by stop and one charge at a time: the charges at a stop look alike to the
        /// context, so each is answered for itself. They may be skipped and stay unknown.
        /// </summary>
        private async Task AskRunningCostsAsync()
        {
            var costs = LedgerRuns.Derive(Records).RunningCosts
                .Where(cost => cost.CostKind == RunningCosts.Unknown)
                .OrderBy(cost => cost.Entry.Time)
                .ToList();
            var stops = new List<List<PlacedEntry>>();
            foreach (var cost in costs)
            {
                if (stops.Count > 0 && stops[^1][^1] is var last
                    && last.Entry.Session == cost.Entry.Session
                    && last.Ship == cost.Ship
                    && cost.Entry.Time - last.Entry.Time <= SameStop)
                {
                    stops[^1].Add(cost);
                }
                else
                {
                    stops.Add([cost]);
                }
            }

            if (stops.Count == 0)
            {
                return;
            }

            output.WriteLine();
            output.WriteLine($"{Plural(costs.Count, "running cost")} of a kind the app can't tell, in {Plural(stops.Count, "stop")}. Each charge is answered for itself.");
            foreach (var stop in stops)
            {
                if (_quit)
                {
                    return;
                }

                var first = stop[0].Entry;
                output.WriteLine();
                output.WriteLine($"At {Where(first)}, {Local(first.Time)}, {ConsoleText.Clean(stop[0].Ship ?? LedgerMeasures.NoShip)}:");
                foreach (var charge in stop)
                {
                    output.WriteLine($"  {Describe(charge.Entry)}");
                    var (reply, picked) = await ChooseAsync("What was it for?", [.. RunningKinds.Select(kind => kind.Text)]);
                    if (reply == Reply.Quit)
                    {
                        return;
                    }

                    if (reply == Reply.Chosen)
                    {
                        await SaveAsync(Label(LabelFor.Entry, RunningKinds[picked], entry: charge.Entry));
                    }
                }
            }
        }

        private LedgerRecord Label(string target, Answer answer, EntryKind? kind = null, LedgerEntry? entry = null)
        {
            var now = time.GetUtcNow();
            return new LedgerRecord
            {
                Kind = LedgerKinds.Label,
                Time = new DateTimeOffset(now.UtcTicks - (now.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero),
                For = target,
                Entry = entry?.Time,
                Amount = entry?.Amount,
                Match = kind?.ToMatch(),
                Place = answer.Place,
                Activity = answer.Activity,
                Part = answer.Part,
                Cost = answer.Cost,
            };
        }

        /// <summary>Appends the answer at once (DATA-8, DATA-10), so that it survives the player closing the terminal.</summary>
        private async Task SaveAsync(LedgerRecord label)
        {
            await LedgerFile.AppendAsync(path, LedgerFile.Line(label), Task.Delay, cancellationToken);
            Records.Add(label);
            Saved++;
        }

        /// <summary>Lists the choices and reads one. An end of input is a stop.</summary>
        private async Task<(Reply Reply, int Choice)> ChooseAsync(string question, IReadOnlyList<string> choices)
        {
            output.WriteLine($"  {question}");
            for (var index = 0; index < choices.Count; index++)
            {
                output.WriteLine($"    {(index + 1).ToString(CultureInfo.InvariantCulture)}. {choices[index]}");
            }

            while (true)
            {
                output.Write("  > ");
                output.Flush();
                var line = (await input.ReadLineAsync(cancellationToken))?.Trim();
                if (line is null || string.Equals(line, "q", StringComparison.OrdinalIgnoreCase))
                {
                    _quit = true;
                    return (Reply.Quit, -1);
                }

                if (string.Equals(line, "s", StringComparison.OrdinalIgnoreCase))
                {
                    return (Reply.Skip, -1);
                }

                if (int.TryParse(line, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1 && number <= choices.Count)
                {
                    return (Reply.Chosen, number - 1);
                }

                output.WriteLine($"  Type a number from 1 to {choices.Count.ToString(CultureInfo.InvariantCulture)}, `s` to skip or `q` to stop.");
            }
        }

        private string Local(DateTimeOffset time) =>
            TimeZoneInfo.ConvertTime(time, local).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

        /// <summary>The entry's local time, its amount, its ship and the stop's name, each text from the game cleaned (GAME-13).</summary>
        private string Describe(LedgerEntry entry)
        {
            var ship = entry.Context?.Ship ?? entry.PilotedShip;
            var place = Where(entry);
            return $"{Local(entry.Time)}  {entry.Amount.ToString("+#,##0;-#,##0;0", CultureInfo.InvariantCulture)} aUEC"
                + (ship is null ? string.Empty : $"  {ConsoleText.Clean(ship)}")
                + (place == "an unknown place" ? string.Empty : $"  at {place}");
        }

        /// <summary>The stop's name on 4.10 is what the context has: the destination of the jump, then the jurisdiction.</summary>
        private static string Where(LedgerEntry entry) =>
            entry.Context?.Destination is { } destination ? ConsoleText.Clean(destination)
            : entry.Context?.Jurisdiction is { } jurisdiction ? ConsoleText.Clean(jurisdiction)
            : "an unknown place";
    }

    /// <summary>A kind of entry in words: "a debit, seated as the pilot, landed, inside an armistice zone".</summary>
    internal static string Describe(EntryKind kind)
    {
        var parts = new List<string> { kind.Credit ? "a credit" : "a debit" };
        if (kind.Seat is { } seat)
        {
            var seated = seat switch
            {
                "ON_FOOT" => "on foot",
                "SEATED" => "seated",
                _ => ConsoleText.Clean(seat.ToLowerInvariant().Replace('_', ' ')),
            };
            parts.Add(kind.Role is { } role ? $"{seated} as {RoleWords(role)}" : seated);
        }
        else if (kind.Role is { } onlyRole)
        {
            parts.Add($"as {RoleWords(onlyRole)}");
        }

        if (kind.Landed is { } landed)
        {
            parts.Add(landed ? "landed" : "in flight");
        }

        if (kind.Armistice is { } armistice)
        {
            parts.Add(armistice == "inside" ? "inside an armistice zone" : "outside an armistice zone");
        }

        if (kind.Monitored is { } monitored)
        {
            parts.Add(monitored == "inside" ? "in monitored space" : "outside monitored space");
        }

        if (kind.Mode is { } mode)
        {
            parts.Add($"in {ConsoleText.Clean(mode.ToLowerInvariant().Replace('_', ' '))} mode");
        }

        return string.Join(", ", parts);
    }

    private static string RoleWords(string role) =>
        role == "PILOT" ? "the pilot" : "a " + ConsoleText.Clean(role.ToLowerInvariant().Replace('_', ' '));
}
