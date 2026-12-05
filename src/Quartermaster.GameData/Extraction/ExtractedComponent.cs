namespace Quartermaster.GameData.Extraction;

/// <summary>
/// A ship component's stats (docs/universe-store.md "Items and Components", docs/game-data.md "A Component's Stats"),
/// each null where it doesn't apply.
/// </summary>
/// <param name="PowerSegments">A power plant's output: the <c>Online</c> state's generation of <c>Power</c>.</param>
/// <param name="PowerDrawSegments">What it draws in its <c>Online</c> state.</param>
/// <param name="ShieldPoints"><c>MaxShieldHealth</c>.</param>
/// <param name="ShieldRegenPointsPerSecond"><c>MaxShieldRegen</c>.</param>
/// <param name="ShieldDownedDelaySeconds"><c>DownedRegenDelay</c>.</param>
/// <param name="ShieldDamagedDelaySeconds"><c>DamagedRegenDelay</c>.</param>
/// <param name="CoolantUnits">A cooler's output of <c>Coolant</c> in its <c>Online</c> state.</param>
/// <param name="QuantumSpeedKmPerSecond"><c>driveSpeed</c>, from metres a second.</param>
/// <param name="SpoolSeconds"><c>spoolUpTime</c>.</param>
/// <param name="CooldownSeconds"><c>cooldownTime</c>.</param>
/// <param name="CapacityScu">A fuel tank's <c>ResourceContainer.capacity</c>.</param>
public sealed record ExtractedComponent(
    double? PowerSegments,
    double? PowerDrawSegments,
    double? ShieldPoints,
    double? ShieldRegenPointsPerSecond,
    double? ShieldDownedDelaySeconds,
    double? ShieldDamagedDelaySeconds,
    double? CoolantUnits,
    double? QuantumSpeedKmPerSecond,
    double? SpoolSeconds,
    double? CooldownSeconds,
    double? CapacityScu);
