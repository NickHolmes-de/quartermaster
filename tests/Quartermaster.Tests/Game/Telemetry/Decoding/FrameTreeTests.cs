using Quartermaster.ConsoleCommands.Telemetry;
using Quartermaster.Game.Telemetry;
using Quartermaster.Game.Telemetry.Decoding;
using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.GameState;
using static Quartermaster.Tests.Game.Telemetry.Frames;

namespace Quartermaster.Tests.Game.Telemetry.Decoding;

/// <summary>The frames are made up.</summary>
public class FrameTreeTests
{
    [Fact]
    public void Walk_AFrameForAllThreeDecoders_ReadsEachFieldOnce()
    {
        var frame = Play(balance: 125_000, landed: true, hydrogen: 0.5f, quantum: 0.25f, contract: ("Made-up delivery", "Made-up Guild", 1, 3));
        var tree = new FrameTree(Schema);
        var signals = new TelemetrySignals(Schema, tree);
        var readings = new TelemetryReadings(Schema, tree);
        var facts = new TelemetryFacts(Schema, tree);

        var values = tree.Walk(frame);

        // Each field's tag is read once, at every depth: as many as the frame holds, not once per decoder's field.
        Assert.Equal(FrameFields.Read(Schema, TelemetryClient.FrameMessage, frame).Count, values.FieldsRead);
        var states = new TelemetryState?[signals.Signals.Count];
        signals.Read(values, states);
        Assert.Equal(new TelemetrySignals(Schema).Decode(frame), signals.ByName(states));
        var read = new double?[readings.Readings.Count];
        readings.Read(values, read);
        Assert.Equal(new TelemetryReadings(Schema).Decode(frame).Values, read);
        Assert.Equal(new TelemetryFacts(Schema).Decode(frame), facts.Read(values, frame));
    }

    [Fact]
    public void Walk_APartSentTwice_KeepsOnlyItsLastOccurrence()
    {
        // The first vehicle part has a speed and a fuel, the last a speed alone: the first's fuel must not stand.
        var frame = new ProtoWriter()
            .Message(3, Vehicle(new ProtoWriter().Float(1, 100).Float(2, 0.5f)))
            .Message(3, Vehicle(new ProtoWriter().Float(1, 50)))
            .ToArray();

        var values = new TelemetryReadings(Schema).Decode(frame);

        Assert.Equal(50, values[GameReadings.Speed]);
        Assert.Equal(0, values[GameReadings.HydrogenFuel]);
    }

    [Fact]
    public void Walk_TwiceOver_GivesEachFrameItsOwnValues()
    {
        var tree = new FrameTree(Schema);
        var readings = new TelemetryReadings(Schema, tree);
        var read = new double?[readings.Readings.Count];

        tree.Walk(Play(hydrogen: 0.5f));
        readings.Read(tree.Walk(OnFootFrame()), read);

        Assert.Null(read[readings.Readings.ToList().IndexOf(GameReadings.HydrogenFuel)]);
    }

    [Fact]
    public void Register_AfterTheFirstWalk_Throws()
    {
        var tree = new FrameTree(Schema);
        tree.Walk(OnFootFrame());

        Assert.Throws<InvalidOperationException>(() => new TelemetrySignals(Schema, tree));
    }

    private static ProtoWriter Vehicle(ProtoWriter instruments) =>
        new ProtoWriter().Message(2, new ProtoWriter().Message(8, new ProtoWriter().Message(3, instruments)));
}
