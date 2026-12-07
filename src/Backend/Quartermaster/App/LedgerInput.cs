using Quartermaster.Game;
using Quartermaster.Game.GameLog;
using Quartermaster.Game.Telemetry.Decoding;
using Quartermaster.GameState;
using Quartermaster.Ledger;

namespace Quartermaster.App;

/// <summary>
/// The adapters that translate each source into the recorder's input, a <see cref="GameEvent"/> (ADR 0010,
/// docs/app-wiring.md "The Wiring"). Each maps a source's type to a case and holds no ledger logic, so that a source that
/// changes, as telemetry will on 5.0, changes only its adapter here.
/// </summary>
internal static class LedgerInput
{
    /// <summary>The game started or stopped, as the detection says at its <c>Changed</c>.</summary>
    /// <param name="version">Reads the game's version from its executable; null when it can't be read.</param>
    public static GameEvent Detection(GameDetection detection, Func<GameInstall?, string?> version) =>
        detection.IsRunning
            ? new GameStarted(detection.StartedAt, detection.Install?.Channel, version(detection.Install))
            : new GameStopped();

    /// <summary>A line of <c>Game.log</c>; null for a kind the recorder does not take.</summary>
    public static GameEvent? Log(GameLogEvent line) => line switch
    {
        BuildNamedLine build => new BuildNamed(build.Build),
        InGameLine inGame => new InUniverse(inGame.Time, inGame.Place),
        JurisdictionEnteredLine jurisdiction => new JurisdictionEntered(jurisdiction.Time, jurisdiction.Jurisdiction),
        QuantumTargetedLine target => new QuantumTargeted(target.Time, target.Destination),
        RouteCalculatedLine route => new RouteCalculated(route.Time, route.Start),

        // The title is left behind, so that it can't reach the ledger (ADR 0022).
        ContractAcceptedLine accepted => new ContractAccepted(accepted.Time, accepted.Contract),
        ContractEndedLine ended => new ContractEnded(ended.Time, ended.Contract, Ending(ended.End)),
        ObjectiveMarkedLine marked => new ObjectiveMarked(marked.Time, marked.Contract, marked.Definition, marked.DefinitionId),
        PurchasedLine purchased => new Purchased(purchased.Time, purchased.Shop, purchased.Item, purchased.Quantity, purchased.ClientPrice),
        BlueprintReceivedLine blueprint => new BlueprintReceived(blueprint.Time, blueprint.Item),
        ShipLostLine lost => new ShipLost(lost.Time, lost.Class, lost.Reason),

        // The reason of a kill is left behind: the ledger's kill keeps only the class (docs/ledger.md "The Log's Other Records").
        ShipKilledLine killed => new ShipKilled(killed.Time, killed.Class),
        MarkerLine marker => Marker(marker),
    };

    /// <summary>How the log says a contract ended, as the ledger's state; a <c>CompletionType</c> that is no word is an end of no known kind.</summary>
    private static ContractEnding Ending(ContractEnd? end) => end switch
    {
        ContractEnd.Completed => ContractEnding.Completed,
        ContractEnd.Failed => ContractEnding.Failed,
        ContractEnd.Abandoned => ContractEnding.Abandoned,
        ContractEnd.Ended or null => ContractEnding.Ended,
        _ => throw new ArgumentOutOfRangeException(nameof(end), end, "Not an end the adapter knows."),
    };

    private static GameEvent? Marker(MarkerLine line) => line.Kind switch
    {
        GameLogKind.JoinedServer => new ServerJoined(line.Time),
        GameLogKind.LeftServer => new ServerLeft(line.Time),
        GameLogKind.Quit => new GameQuit(line.Time),
        GameLogKind.ArmisticeEntered => new ArmisticeCrossed(Inside: true, line.Time),
        GameLogKind.ArmisticeLeft => new ArmisticeCrossed(Inside: false, line.Time),
        GameLogKind.MonitoredSpaceEntered => new MonitoredCrossed(Inside: true, line.Time),
        GameLogKind.MonitoredSpaceLeft => new MonitoredCrossed(Inside: false, line.Time),
        GameLogKind.ShipCalled => new ShipCalled(line.Time),
        GameLogKind.QuantumArrived => new QuantumArrived(line.Time),
        GameLogKind.Claimed => new Claimed(line.Time),
        _ => null,
    };

    /// <summary>
    /// What a frame says, as the feed passes it on when it changed: the ship's facts, then the tracked contract, so
    /// that a contract's record has the ship it was tracked in.
    /// </summary>
    public static GameEvent[] Frame(FrameFacts facts, DateTimeOffset time) =>
    [
        new ShipFacts(facts.Seat, facts.Role, facts.Ship, facts.Landed, facts.Power, time),
        new ContractTracked(
            facts.Contract is { } contract ? new ContractFacts(contract.Title, contract.Issuer, contract.Done, contract.Total) : null,
            time),
    ];

    /// <summary>
    /// Subscribes to the layer's balance and fuels, and passes each change on as a case, so that the stream runs while
    /// the game does. Disposing what it returns ends the subscriptions.
    /// </summary>
    public static IDisposable[] SubscribeReadings(GameStateLayer layer, Action<GameEvent> take) =>
    [
        layer.SubscribeReading(GameReadings.Balance, value => take(new BalanceRead(Sample(value)))),
        layer.SubscribeReading(GameReadings.HydrogenFuel, value => take(new FuelRead(FuelKind.Hydrogen, Sample(value)))),
        layer.SubscribeReading(GameReadings.QuantumFuel, value => take(new FuelRead(FuelKind.Quantum, Sample(value)))),
    ];

    private static Sample? Sample(ReadingValue? value) => value is null ? null : new Sample(value.Number, value.Time);
}
