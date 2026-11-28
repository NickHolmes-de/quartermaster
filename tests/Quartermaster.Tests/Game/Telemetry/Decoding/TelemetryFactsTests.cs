using Quartermaster.Game.Telemetry.Decoding;
using Quartermaster.Game.Telemetry.Protobuf;
using static Quartermaster.Tests.Game.Telemetry.Frames;

namespace Quartermaster.Tests.Game.Telemetry.Decoding;

/// <summary>The frames are made up.</summary>
public class TelemetryFactsTests
{
    private readonly TelemetryFacts _facts = new(Schema);

    [Fact]
    public void Decode_ASeatedPlayerInAShip_GivesTheNamesWithoutThePrefix()
    {
        var facts = _facts.Decode(Play(landed: true, power: true));

        Assert.Equal(new FrameFacts("SEATED", "PILOT", "AEGS_Example", true, true), facts);
    }

    [Fact]
    public void Decode_AFlagMissingInAShipThatIsSent_IsFalse()
    {
        var facts = _facts.Decode(Play(landed: false, power: false));

        Assert.False(facts.Landed);
        Assert.False(facts.Power);
    }

    [Fact]
    public void Decode_OnFoot_KnowsNoShip()
    {
        var facts = _facts.Decode(Play(locomotion: OnFoot, role: null, ship: null));

        Assert.Equal(new FrameFacts("ON_FOOT", null, null, null, null), facts);
    }

    [Fact]
    public void Decode_ARoleThatWentMissing_IsUnknown()
    {
        Assert.Null(_facts.Decode(Play(role: null)).Role);
    }

    [Fact]
    public void Decode_AStateTheTableDoesNotNameButTheSchemaHas_IsKeptAsTheGameNamesIt()
    {
        Assert.Equal("EVA", _facts.Decode(Play(locomotion: Eva, role: null, ship: null)).Seat);
    }

    [Fact]
    public void Decode_AStateTheSchemaDoesNotHave_IsKeptAsItsNumber()
    {
        Assert.Equal("9", _facts.Decode(Play(locomotion: 9, role: null, ship: null)).Seat);
    }

    [Fact]
    public void Decode_TheInstanceName_IsNeverRead()
    {
        var facts = _facts.Decode(Play());

        Assert.DoesNotContain("instance_name_made_up", $"{facts}", StringComparison.Ordinal);
    }

    [Fact]
    public void Decode_AnEnumWithTwoNamesForANumber_TakesTheFirst()
    {
        Assert.Equal("SEATED", new TelemetryFacts(SchemaWithAlias).Decode(Play()).Seat);
    }

    [Fact]
    public void Decode_ABuildWithoutTheFields_KnowsNothing()
    {
        Assert.Equal(default, new TelemetryFacts(ProtoSchema.Empty).Decode(Play()));
    }

    [Fact]
    public void Decode_ATrackedContract_GivesItsTitleGiverAndObjectives()
    {
        var facts = _facts.Decode(Play(contract: ("Made-up delivery", "Made-up Guild", 1, 3)));

        Assert.Equal(new TrackedContract("Made-up delivery", "Made-up Guild", 1, 3), facts.Contract);
    }

    [Fact]
    public void Decode_AContractWithNoGiver_KeepsNoIssuer()
    {
        var facts = _facts.Decode(Play(contract: ("Made-up delivery", null, 0, 2)));

        Assert.Equal(new TrackedContract("Made-up delivery", null, 0, 2), facts.Contract);
    }

    [Fact]
    public void Decode_NoTrackedContract_IsNull()
    {
        Assert.Null(_facts.Decode(Play()).Contract);
    }

    [Fact]
    public void Decode_ABuildWhoseContractHasNoTitle_KnowsNoContract()
    {
        Assert.Null(new TelemetryFacts(ProtoSchema.Empty).Decode(Play(contract: ("x", "y", 1, 1))).Contract);
    }

    [Fact]
    public void Decode_ThePlayersBalance_IsAReadingOfTheFrame()
    {
        var readings = new TelemetryReadings(Schema).Decode(Play(balance: 125_000));

        Assert.Equal(125_000, readings["balance"]);
    }

    [Fact]
    public void Decode_TheFuels_AreReadingsOfTheFrame()
    {
        var readings = new TelemetryReadings(Schema).Decode(Play(hydrogen: 0.72f, quantum: 0.5f));

        Assert.Equal(0.72, readings["hydrogen_fuel"]!.Value, 6);
        Assert.Equal(0.5, readings["quantum_fuel"]);
    }
}
