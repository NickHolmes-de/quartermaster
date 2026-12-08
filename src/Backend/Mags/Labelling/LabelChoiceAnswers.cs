using Mags.Ledger;
using Mags.Protocol;

namespace Mags.Labelling;

/// <summary>
/// Where each answer places an entry: the fields of the <c>label</c> record it stands for (docs/ledger-runs.md "A Label"),
/// one table that <c>mags label</c> and the report window's page both write through.
/// </summary>
internal static class LabelChoiceAnswers
{
    public static LabelAnswer Of(LabelChoice choice) => choice switch
    {
        LabelChoice.ContractEarning => new(LabelPlaces.Run, Activities.Contract, RunParts.Earning),
        LabelChoice.TradeEarning => new(LabelPlaces.Run, Activities.Trade, RunParts.Earning),
        LabelChoice.MiningEarning => new(LabelPlaces.Run, Activities.Mining, RunParts.Earning),
        LabelChoice.SalvageEarning => new(LabelPlaces.Run, Activities.Salvage, RunParts.Earning),
        LabelChoice.IncomeApart => new(LabelPlaces.Apart),
        LabelChoice.ContractCost => new(LabelPlaces.Run, Activities.Contract, RunParts.Cost),
        LabelChoice.TradeCost => new(LabelPlaces.Run, Activities.Trade, RunParts.Cost),
        LabelChoice.MiningCost => new(LabelPlaces.Run, Activities.Mining, RunParts.Cost),
        LabelChoice.RefineryFee => new(LabelPlaces.Run, Activities.Mining, RunParts.Refining),
        LabelChoice.SalvageCost => new(LabelPlaces.Run, Activities.Salvage, RunParts.Cost),
        LabelChoice.RunningFuel => new(LabelPlaces.Running, Cost: RunningCosts.Fuel),
        LabelChoice.RunningAmmunition => new(LabelPlaces.Running, Cost: RunningCosts.Ammunition),
        LabelChoice.RunningRepair => new(LabelPlaces.Running, Cost: RunningCosts.Repair),
        LabelChoice.RunningUnknown => new(LabelPlaces.Running, Cost: RunningCosts.Unknown),
        LabelChoice.SpendingApart => new(LabelPlaces.Apart),
        _ => throw new ArgumentOutOfRangeException(nameof(choice), choice, "No label has this answer."),
    };
}
