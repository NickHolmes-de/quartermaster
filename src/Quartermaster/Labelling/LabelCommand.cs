using System.CommandLine;
using System.Globalization;
using Quartermaster.App;
using Quartermaster.ConsoleCommands;
using Quartermaster.Ledger;
using Quartermaster.Reports;

namespace Quartermaster.Labelling;

/// <summary>
/// <c>Quartermaster.exe label [--keep-open]</c>: asks about each kind of entry the rules can't place, one kind at a
/// time, and appends each answer to the ledger as a <c>label</c> record as soon as it is given (docs/ledger-runs.md "The
/// Question", docs/app-commands.md "The Console Commands"). A label is never a change to a raw event (DATA-10): the runs
/// and the report are worked out again from the raw events and the labels at the next load.
/// </summary>
internal static class LabelCommand
{
    public const string Name = "label";

    public static Command Create()
    {
        var session = new ConsoleSession();
        var command = new Command(Name, "Answer what each kind of entry the app can't place is, so that the report places it. Each kind is asked about once.")
        {
            session.KeepOpen,
        };
        command.SetAction((parse, cancellation) => session.RunAsync(
            parse,
            () => RunAsync(Path.Combine(AppFolder.Path, LedgerFile.FileName), Console.In, Console.Out, Console.Error, TimeProvider.System, TimeZoneInfo.Local, cancellation)));
        return command;
    }

    /// <summary>What a player can answer, in the order the questions list them.</summary>
    private sealed record Answer(string Text, string Place, string? Activity = null, string? Part = null, string? Cost = null)
    {
        /// <summary>Where the answer places the entries.</summary>
        public LabelAnswer Fields => new(Place, Activity, Part, Cost);
    }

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

    /// <summary>The player chose the choice at <paramref name="Index"/>, from 0.</summary>
    private sealed record Chosen(int Index);

    /// <summary>The player skipped the question.</summary>
    private sealed record Skipped;

    /// <summary>The player stopped, or the input ended.</summary>
    private sealed record Quit;

    /// <summary>The player's reply to a question.</summary>
    private union Reply(Chosen, Skipped, Quit);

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

        // The runs, derived once, and again only after an answer is saved, since an answer changes them.
        private LedgerRunSet? _runs;

        public List<LedgerRecord> Records { get; } = [];

        public int Saved { get; private set; }

        private LedgerRunSet Runs => _runs ??= LedgerRuns.Derive(Records);

        public async Task AskAsync()
        {
            var set = Runs;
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
                if (await ChooseAsync("Are these all one thing?", ["yes", "no, ask about each"]) is not Chosen { Index: var choice })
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

            if (await ChooseAsync(entries.Count > 1 ? "What are they?" : "What is it?", [.. answers.Select(answer => answer.Text)]) is Chosen chosen)
            {
                await SaveAsync(LedgerRecord.Label(time.GetUtcNow(), answers[chosen.Index].Fields, kind));
            }
        }

        /// <summary>Asks about one entry; true when the player chose to stop.</summary>
        private async Task<bool> AskEntryAsync(LedgerEntry entry, Answer[] answers)
        {
            var reply = await ChooseAsync("What is it?", [.. answers.Select(answer => answer.Text)]);
            if (reply is Chosen chosen)
            {
                await SaveAsync(LedgerRecord.Label(time.GetUtcNow(), answers[chosen.Index].Fields, entry));
            }

            return reply switch
            {
                Quit => true,
                Chosen or Skipped => false,
            };
        }

        private bool HasUnknownRunningCosts() =>
            Runs.RunningCosts.Any(cost => cost.Kind == RunningCostKind.Unknown);

        /// <summary>
        /// The running costs of unknown kind, by stop and one charge at a time: the charges at a stop look alike to the
        /// context, so each is answered for itself. They may be skipped and stay unknown.
        /// </summary>
        private async Task AskRunningCostsAsync()
        {
            var costs = Runs.RunningCosts.Where(cost => cost.Kind == RunningCostKind.Unknown).ToList();
            var stops = LedgerStops.Of(costs);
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
                    switch (await ChooseAsync("What was it for?", [.. RunningKinds.Select(kind => kind.Text)]))
                    {
                        case Quit:
                            return;
                        case Chosen chosen:
                            await SaveAsync(LedgerRecord.Label(time.GetUtcNow(), RunningKinds[chosen.Index].Fields, charge.Entry));
                            break;
                        case Skipped:
                            break;
                    }
                }
            }
        }

        /// <summary>Appends the answer at once (DATA-8, DATA-10), so that it survives the player closing the terminal.</summary>
        private async Task SaveAsync(LedgerRecord label)
        {
            await LedgerFile.AppendAsync(path, LedgerFile.Line(label), Task.Delay, cancellationToken);
            Records.Add(label);
            _runs = null;
            Saved++;
        }

        /// <summary>Lists the choices and reads one. An end of input is a stop.</summary>
        private async Task<Reply> ChooseAsync(string question, IReadOnlyList<string> choices)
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
                    return new Quit();
                }

                if (string.Equals(line, "s", StringComparison.OrdinalIgnoreCase))
                {
                    return new Skipped();
                }

                if (int.TryParse(line, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1 && number <= choices.Count)
                {
                    return new Chosen(number - 1);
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
                Seats.OnFoot => "on foot",
                Seats.Seated => "seated",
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
        role == CrewRoles.Pilot ? "the pilot" : "a " + ConsoleText.Clean(role.ToLowerInvariant().Replace('_', ' '));
}
