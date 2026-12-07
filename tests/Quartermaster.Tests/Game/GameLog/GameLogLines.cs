using Quartermaster.Game.GameLog;

namespace Quartermaster.Tests.Game.GameLog;

/// <summary>Makes and takes apart <see cref="GameLogEvent"/>s by kind and value, so that a test can list them in a table.</summary>
internal static class GameLogLines
{
    /// <summary>
    /// The event of a kind, with its value for a kind that carries one; for a contract line the value is its contract's
    /// ID, as <see cref="Value"/> gives it, and for a purchase its item, and its other values are none.
    /// </summary>
    public static GameLogEvent Line(GameLogKind kind, DateTimeOffset time, string? value = null) => kind switch
    {
        GameLogKind.BuildNamed => new BuildNamedLine(time, value),
        GameLogKind.InGame => new InGameLine(time, value),
        GameLogKind.JurisdictionEntered => new JurisdictionEnteredLine(time, value),
        GameLogKind.QuantumTargeted => new QuantumTargetedLine(time, value),
        GameLogKind.RouteCalculated => new RouteCalculatedLine(time, value),
        GameLogKind.ContractAccepted => new ContractAcceptedLine(time, Id(value), null),
        GameLogKind.ContractEnded => new ContractEndedLine(time, Id(value), null),
        GameLogKind.ObjectiveMarked => new ObjectiveMarkedLine(time, Id(value), null, null),
        GameLogKind.Purchased => new PurchasedLine(time, null, value, null, null),
        GameLogKind.BlueprintReceived => new BlueprintReceivedLine(time, value),
        GameLogKind.ShipLost => new ShipLostLine(time, value, null),
        GameLogKind.ShipKilled => new ShipKilledLine(time, value, null),
        _ => new MarkerLine(kind, time),
    };

    private static Guid? Id(string? value) => value is null ? null : Guid.Parse(value);

    /// <summary>
    /// The value an event carries; null for a marker. A contract line carries several, so it gives its contract's ID
    /// here, and its tests read its other values from its case.
    /// </summary>
    public static string? Value(GameLogEvent line) => line switch
    {
        BuildNamedLine build => build.Build,
        InGameLine inGame => inGame.Place,
        JurisdictionEnteredLine jurisdiction => jurisdiction.Jurisdiction,
        QuantumTargetedLine target => target.Destination,
        RouteCalculatedLine route => route.Start,
        ContractAcceptedLine accepted => accepted.Contract?.ToString(),
        ContractEndedLine ended => ended.Contract?.ToString(),
        ObjectiveMarkedLine marked => marked.Contract?.ToString(),
        PurchasedLine purchased => purchased.Item,
        BlueprintReceivedLine blueprint => blueprint.Item,
        ShipLostLine lost => lost.Class,
        ShipKilledLine killed => killed.Class,
        MarkerLine => null,
    };
}
