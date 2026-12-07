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

        // The recorder takes no contract line yet (ADR 0022, #530).
        ContractAcceptedLine or ContractEndedLine or ObjectiveMarkedLine => null,
        MarkerLine marker => Marker(marker),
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
