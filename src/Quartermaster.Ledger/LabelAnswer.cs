namespace Quartermaster.Ledger;

/// <summary>Where a player's answer places an entry: the fields a <c>label</c> record gives it.</summary>
/// <param name="Place">One of <see cref="LabelPlaces"/>.</param>
/// <param name="Activity">For <c>run</c>: one of <see cref="Activities"/>.</param>
/// <param name="Part">For <c>run</c>: one of <see cref="RunParts"/>.</param>
/// <param name="Cost">For <c>running</c>: one of <see cref="RunningCosts"/>.</param>
public readonly record struct LabelAnswer(string Place, string? Activity = null, string? Part = null, string? Cost = null);
