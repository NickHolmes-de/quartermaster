using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>
/// An answer to what an unplaced entry is (docs/ledger-runs.md "The Question"), written as its camelCase name, so that
/// no text crosses the pipe for it: the window words it, and the app writes the label it stands for.
/// </summary>
[JsonConverter(typeof(LabelChoiceConverter))]
public enum LabelChoice
{
    ContractEarning,
    TradeEarning,
    MiningEarning,
    SalvageEarning,
    IncomeApart,
    ContractCost,
    TradeCost,
    MiningCost,
    RefineryFee,
    SalvageCost,
    RunningFuel,
    RunningAmmunition,
    RunningRepair,
    RunningUnknown,
    SpendingApart,
}

/// <summary>
/// The answers offered for each question, in the order `mags label` lists them, so that the window offers them and the
/// app takes only one of them (LOCAL-16).
/// </summary>
public static class LabelChoices
{
    /// <summary>The answers for a credit.</summary>
    public static IReadOnlyList<LabelChoice> Credit { get; } =
    [
        LabelChoice.ContractEarning,
        LabelChoice.TradeEarning,
        LabelChoice.MiningEarning,
        LabelChoice.SalvageEarning,
        LabelChoice.IncomeApart,
    ];

    /// <summary>The answers for a debit.</summary>
    public static IReadOnlyList<LabelChoice> Debit { get; } =
    [
        LabelChoice.ContractCost,
        LabelChoice.TradeCost,
        LabelChoice.MiningCost,
        LabelChoice.RefineryFee,
        LabelChoice.SalvageCost,
        LabelChoice.RunningFuel,
        LabelChoice.RunningAmmunition,
        LabelChoice.RunningRepair,
        LabelChoice.RunningUnknown,
        LabelChoice.SpendingApart,
    ];

    /// <summary>The answers for a running cost of unknown kind.</summary>
    public static IReadOnlyList<LabelChoice> Charge { get; } =
    [
        LabelChoice.RunningFuel,
        LabelChoice.RunningAmmunition,
        LabelChoice.RunningRepair,
    ];
}

/// <summary>
/// A kind of entry the rules can't place, with its entries (docs/ledger-runs.md "The Question"), as the report window's
/// page lists it. Its texts are the app's, and the window cleans them (GAME-22).
/// </summary>
/// <param name="Id">What a <see cref="UiMessage.SetLabel"/> names to answer for the whole kind, within its listing.</param>
/// <param name="Credit">Whether its entries are credits, so that the window offers <see cref="LabelChoices.Credit"/>, else <see cref="LabelChoices.Debit"/>.</param>
/// <param name="Words">The kind in words, as "a debit, on foot, inside an armistice zone".</param>
/// <param name="Count">How many entries the kind has, those a list cut to fit the bound left out included.</param>
public sealed record UnplacedKind(int Id, bool Credit, string Words, int Count, IReadOnlyList<UnplacedEntry> Entries);

/// <summary>One entry of a kind, or one charge at a stop, with what names it in a <see cref="UiMessage.SetLabel"/>.</summary>
/// <param name="Text">Its local time, its amount, the ship and the stop's name.</param>
public sealed record UnplacedEntry(int Id, string Text);

/// <summary>
/// The running costs of unknown kind charged at one stop, each answered for itself with <see cref="LabelChoices.Charge"/>
/// (docs/ledger-runs.md "The Question").
/// </summary>
/// <param name="Words">The stop, the time of its first charge and the ship.</param>
public sealed record UnknownCharges(string Words, IReadOnlyList<UnplacedEntry> Charges);

/// <summary>Writes a <see cref="LabelChoice"/> as its camelCase name, and reads no number.</summary>
internal sealed class LabelChoiceConverter() : JsonStringEnumConverter<LabelChoice>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
