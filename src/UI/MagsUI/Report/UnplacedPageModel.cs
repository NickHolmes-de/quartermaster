using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using Mags.Protocol;
using Mags.Protocol.Text;

namespace MagsUI.Report;

/// <summary>A page of the report window, listed by its title beside the page shown.</summary>
internal abstract class ReportWindowPage(string title)
{
    /// <summary>Its title, in the window's list and above it.</summary>
    public string Title { get; } = title;
}

/// <summary>
/// The report window's unplaced entries' page (docs/report-window.md "Labelling the Unplaced Entries"), in place of
/// <c>mags label</c>: each kind of entry the rules can't place, with its entries and the question <c>mags label</c>
/// asks with its answers as buttons, then the running costs of unknown kind by stop, each charge with its own
/// (docs/ledger-runs.md "The Question"). An answer is sent (<see cref="Answered"/>) and the page waits, its buttons off, until the app sends the
/// list again, so that no second answer names a list since replaced. Every text from the app is cleaned (GAME-22).
/// </summary>
internal sealed class UnplacedPageModel() : ReportWindowPage("Unplaced entries"), INotifyPropertyChanged
{
    /// <summary>What the page says when no entry waits.</summary>
    public const string NothingWaits = "Nothing waits for a label. The report places every entry.";

    private string? _note = ReportModel.NotConnected;
    private IReadOnlyList<UnplacedKindModel> _kinds = [];
    private IReadOnlyList<UnplacedStopModel> _stops = [];
    private bool _canAnswer;
    private bool _answered;

    // The kinds the player said are not all one thing, by their words, so that the choice outlasts the list an answer
    // brings, as each list's kinds are new.
    private readonly HashSet<string> _split = new(StringComparer.Ordinal);

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised with the answer the player chose, to send.</summary>
    public event Action<UiMessage.SetLabel>? Answered;

    /// <summary>A note above the list, or null for none.</summary>
    public string? Note
    {
        get => _note;
        private set
        {
            _note = value;
            Changed(nameof(Note));
        }
    }

    /// <summary>The kinds of unplaced entries, the one with the most first.</summary>
    public IReadOnlyList<UnplacedKindModel> Kinds
    {
        get => _kinds;
        private set
        {
            _kinds = value;
            Changed(nameof(Kinds));
        }
    }

    /// <summary>The stops with running costs of unknown kind.</summary>
    public IReadOnlyList<UnplacedStopModel> Stops
    {
        get => _stops;
        private set
        {
            _stops = value;
            Changed(nameof(Stops));
            Changed(nameof(HasStops));
        }
    }

    /// <summary>Whether there are running costs of unknown kind, so that their heading shows.</summary>
    public bool HasStops => _stops.Count > 0;

    /// <summary>Whether an answer may be given: a list is shown and no answer is on its way.</summary>
    public bool CanAnswer
    {
        get => _canAnswer;
        private set
        {
            _canAnswer = value;
            Changed(nameof(CanAnswer));
        }
    }

    /// <summary>Shows <paramref name="note"/> alone, while there is no list to answer.</summary>
    public void Wait(string note)
    {
        Note = note;
        Kinds = [];
        Stops = [];
        CanAnswer = false;
        _answered = false;
    }

    /// <summary>
    /// Shows the list the app sent, cleaned, with a note when nothing waits or entries were left out; true when it
    /// follows an answer, which may have placed entries the report's pages show.
    /// </summary>
    public bool Show(AppMessage.UnplacedEntries list)
    {
        var answered = _answered;
        _answered = false;
        Kinds =
        [
            .. list.Kinds.Select(kind => new UnplacedKindModel(
                kind,
                (id, choice) => Answer(list.Listing, id, choice),
                _split.Contains(kind.Words),
                split => Split(kind.Words, split))),
        ];
        Stops =
        [
            .. list.Stops.Select(stop => new UnplacedStopModel(
                UnsafeCharacters.Replace(stop.Words),
                [.. stop.Charges.Select(charge => new UnplacedEntryModel(charge, LabelChoices.Charge, shown: true, (id, choice) => Answer(list.Listing, id, choice)))])),
        ];
        Note = list.Kinds.Count == 0 && list.Stops.Count == 0 && list.LeftOut == 0 ? NothingWaits
            : list.LeftOut > 0 ? LeftOut(list.LeftOut)
            : null;
        CanAnswer = true;
        return answered;
    }

    /// <summary>The note on the entries a list left out.</summary>
    public static string LeftOut(int entries) =>
        entries == 1
            ? "The last entry is left out, since the list is too long to send. It shows once others are answered."
            : $"The last {entries.ToString(CultureInfo.InvariantCulture)} entries are left out, since the list is too long to send. They show once others are answered.";

    private void Answer(int listing, int id, LabelChoice choice)
    {
        if (!CanAnswer)
        {
            return;
        }

        CanAnswer = false;
        _answered = true;
        Answered?.Invoke(new UiMessage.SetLabel(listing, id, choice));
    }

    private void Split(string words, bool split)
    {
        if (split)
        {
            _split.Add(words);
        }
        else
        {
            _split.Remove(words);
        }
    }

    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}

/// <summary>
/// A kind of unplaced entry: its words, its entries, and the question with its answers, for the kind whole or, once the
/// player says they are not all one thing, for each entry on its own.
/// </summary>
internal sealed class UnplacedKindModel : INotifyPropertyChanged
{
    private readonly Action<bool>? _splitChanged;
    private bool _eachOnItsOwn;

    /// <param name="split">Whether the player said before that its entries are not all one thing.</param>
    /// <param name="splitChanged">Told as the player changes that.</param>
    public UnplacedKindModel(UnplacedKind kind, Action<int, LabelChoice> answer, bool split = false, Action<bool>? splitChanged = null)
    {
        var offered = kind.Credit ? LabelChoices.Credit : LabelChoices.Debit;
        Words = UnsafeCharacters.Replace(kind.Words);
        Entries = [.. kind.Entries.Select(entry => new UnplacedEntryModel(entry, offered, shown: false, answer))];
        Choices = [.. offered.Select(choice => new LabelChoiceModel(LabelWords.Of(choice), new RelayCommand(() => answer(kind.Id, choice))))];

        // The kind's whole count, since an answer for the kind labels the entries a cut list left out too.
        Splits = kind.Count > 1;
        Question = Splits ? "What are they?" : "What is it?";
        var more = kind.Count - kind.Entries.Count;
        More = more > 0 ? $"And {more.ToString(CultureInfo.InvariantCulture)} more of this kind, not shown." : null;
        _eachOnItsOwn = split && Splits;
        foreach (var entry in Entries)
        {
            entry.ShowsChoices = _eachOnItsOwn;
        }

        _splitChanged = splitChanged;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The kind in words, as "a debit, on foot, inside an armistice zone".</summary>
    public string Words { get; }

    /// <summary>Its entries, oldest first.</summary>
    public IReadOnlyList<UnplacedEntryModel> Entries { get; }

    /// <summary>The answers for the kind whole.</summary>
    public IReadOnlyList<LabelChoiceModel> Choices { get; }

    /// <summary>The question for the kind whole.</summary>
    public string Question { get; }

    /// <summary>Whether it may be answered entry by entry: it has more than one entry.</summary>
    public bool Splits { get; }

    /// <summary>How many of its entries a cut list left out, in words, or null for none.</summary>
    public string? More { get; }

    /// <summary>
    /// The player's "these are not all one thing": each entry is answered on its own, as <c>mags label</c>'s "no, ask
    /// about each", so that a kind that mixes things is not given one answer.
    /// </summary>
    public bool EachOnItsOwn
    {
        get => _eachOnItsOwn;
        set
        {
            if (value == _eachOnItsOwn)
            {
                return;
            }

            _eachOnItsOwn = value;
            foreach (var entry in Entries)
            {
                entry.ShowsChoices = value;
            }

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EachOnItsOwn)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AnsweredWhole)));
            _splitChanged?.Invoke(value);
        }
    }

    /// <summary>Whether the kind is answered whole, so that its question and answers show.</summary>
    public bool AnsweredWhole => !_eachOnItsOwn;
}

/// <summary>An entry, or a charge, with its answers, shown while it is answered on its own.</summary>
internal sealed class UnplacedEntryModel : INotifyPropertyChanged
{
    private bool _showsChoices;

    public UnplacedEntryModel(UnplacedEntry entry, IReadOnlyList<LabelChoice> offered, bool shown, Action<int, LabelChoice> answer)
    {
        Text = UnsafeCharacters.Replace(entry.Text);
        _showsChoices = shown;
        var charge = ReferenceEquals(offered, LabelChoices.Charge);
        Choices = [.. offered.Select(choice => new LabelChoiceModel(charge ? LabelWords.OfCharge(choice) : LabelWords.Of(choice), new RelayCommand(() => answer(entry.Id, choice))))];
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Its local time, its amount, the ship and the stop's name.</summary>
    public string Text { get; }

    /// <summary>Its answers.</summary>
    public IReadOnlyList<LabelChoiceModel> Choices { get; }

    /// <summary>Whether its answers show: always for a charge, and for an entry once its kind is answered entry by entry.</summary>
    public bool ShowsChoices
    {
        get => _showsChoices;
        set
        {
            _showsChoices = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowsChoices)));
        }
    }
}

/// <summary>A stop with running costs of unknown kind, each charge answered for itself.</summary>
/// <param name="Words">The stop, the time of its first charge and the ship.</param>
internal sealed record UnplacedStopModel(string Words, IReadOnlyList<UnplacedEntryModel> Charges);

/// <summary>An answer's button: its words and what it sends.</summary>
internal sealed record LabelChoiceModel(string Text, ICommand Command);

/// <summary>The answers in words, as <c>mags label</c> words them (docs/ledger-runs.md "The Question").</summary>
internal static class LabelWords
{
    public static string Of(LabelChoice choice) => choice switch
    {
        LabelChoice.ContractEarning => "The earning of a contract, its reward",
        LabelChoice.TradeEarning => "The earning of trade, a sale",
        LabelChoice.MiningEarning => "The earning of mining, a sale of ore",
        LabelChoice.SalvageEarning => "The earning of salvage, a sale",
        LabelChoice.IncomeApart => "Income kept apart, no activity's earning",
        LabelChoice.ContractCost => "A cost of a contract",
        LabelChoice.TradeCost => "A cost of trade, a purchase of cargo",
        LabelChoice.MiningCost => "A cost of mining, a purchase for mining",
        LabelChoice.RefineryFee => "The refinery's fee, for mining",
        LabelChoice.SalvageCost => "A cost of salvage, a purchase for salvage",
        LabelChoice.RunningFuel => "A running cost of the ship: fuel",
        LabelChoice.RunningAmmunition => "A running cost of the ship: ammunition",
        LabelChoice.RunningRepair => "A running cost of the ship: repair",
        LabelChoice.RunningUnknown => "A running cost of the ship, of a kind not yet known",
        LabelChoice.SpendingApart => "Spending kept apart, no activity's cost",
        _ => choice.ToString(),
    };

    /// <summary>A running cost's kind alone, for a charge, whose question asks what it was for.</summary>
    public static string OfCharge(LabelChoice choice) => choice switch
    {
        LabelChoice.RunningFuel => "Fuel",
        LabelChoice.RunningAmmunition => "Ammunition",
        LabelChoice.RunningRepair => "Repair",
        _ => Of(choice),
    };
}
