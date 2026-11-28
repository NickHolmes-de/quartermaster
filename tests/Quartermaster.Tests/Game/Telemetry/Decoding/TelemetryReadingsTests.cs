using Quartermaster.Game.Telemetry.Decoding;
using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.GameState;
using static Quartermaster.Tests.Game.Telemetry.Frames;

namespace Quartermaster.Tests.Game.Telemetry.Decoding;

public class TelemetryReadingsTests
{
    private readonly TelemetryReadings _readings = new(Schema);

    [Fact]
    public void Table_NamesEveryReading()
    {
        Assert.Equal(
            GameReadings.All.Select(reading => reading.Id).Order(StringComparer.Ordinal),
            TelemetryReadings.Table.Select(field => field.Reading).Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Readings_ABuildWithoutTheHullAndShields_FeedsTheOthers()
    {
        Assert.Equal(
            [
                GameReadings.HydrogenFuel, GameReadings.QuantumFuel, GameReadings.Balance, GameReadings.BoostReserves, GameReadings.Speed, GameReadings.RadarAltitude,
                GameReadings.Health, GameReadings.Oxygen, GameReadings.Hunger, GameReadings.Thirst,
                GameReadings.HeartRate, GameReadings.Decoys, GameReadings.Noise,
            ],
            _readings.Readings);
        Assert.Equal([GameReadings.Hull, GameReadings.Shields], new TelemetryReadings(Schema50).Readings.TakeLast(2));
    }

    [Fact]
    public void Readings_AnEmptySchema_FeedsNone()
    {
        Assert.Empty(new TelemetryReadings(ProtoSchema.Empty).Readings);
        Assert.Empty(new TelemetryReadings(ProtoSchema.Empty).Decode(Ship(Instruments(speed: 1))));
    }

    [Fact]
    public void Decode_TheInstruments_ReadsEachFloat()
    {
        var values = _readings.Decode(Ship(Instruments(speed: 212.5f, fuel: 0.98f, boost: 0.5f, radar: 1234f)));

        Assert.Equal(212.5, values[GameReadings.Speed]);
        Assert.Equal(0.98, values[GameReadings.HydrogenFuel]!.Value, 6);
        Assert.Equal(0.5, values[GameReadings.BoostReserves]);
        Assert.Equal(1234, values[GameReadings.RadarAltitude]);
    }

    [Fact]
    public void Decode_AFieldMissingInAPartThatIsSent_IsZero()
    {
        var values = _readings.Decode(Ship(Instruments(speed: 10)));

        Assert.Equal(0, values[GameReadings.HydrogenFuel]);
        Assert.Equal(0, values[GameReadings.BoostReserves]);
        Assert.Equal(0, values[GameReadings.RadarAltitude]);
    }

    [Fact]
    public void Decode_AVehicleWithNoInstruments_IsZero()
    {
        Assert.Equal(0, _readings.Decode(Frame(vehicleState: new ProtoWriter().String(1, "ship_made_up")))[GameReadings.Speed]);
    }

    [Fact]
    public void Decode_OnFoot_MakesTheShipsAndTheWeaponsReadingsUnknown()
    {
        var values = _readings.Decode(OnFoot(Vitals(health: (100, 100))));

        foreach (var id in new[] { GameReadings.HydrogenFuel, GameReadings.BoostReserves, GameReadings.Speed, GameReadings.RadarAltitude, GameReadings.Decoys, GameReadings.Noise })
        {
            Assert.Null(values[id]);
        }

        Assert.Equal(1, values[GameReadings.Health]);
    }

    [Fact]
    public void Decode_FltMax_IsUnknown()
    {
        var values = _readings.Decode(Ship(Instruments(speed: 5, radar: float.MaxValue)));

        Assert.Null(values[GameReadings.RadarAltitude]);
        Assert.Equal(5, values[GameReadings.Speed]);
    }

    [Fact]
    public void Decode_AGauge_IsItsCurrentOverItsMax()
    {
        var values = _readings.Decode(OnFoot(Vitals(health: (75, 100), oxygen: (0.25f, 1), hunger: (50, 100), thirst: (10, 40))));

        Assert.Equal(0.75, values[GameReadings.Health]);
        Assert.Equal(0.25, values[GameReadings.Oxygen]);
        Assert.Equal(0.5, values[GameReadings.Hunger]);
        Assert.Equal(0.25, values[GameReadings.Thirst]);
    }

    [Fact]
    public void Decode_TheHeartRate_IsItsFloatAsItIs()
    {
        var values = _readings.Decode(OnFoot(Vitals(health: (100, 100)).Float(7, 87.5f)));

        Assert.Equal(87.5, values[GameReadings.HeartRate]);
        Assert.Equal(1, values[GameReadings.Health]);
    }

    [Fact]
    public void Decode_TheHeartRate_IsUnknownWithoutTheActorAndZeroWhenLeftOut()
    {
        Assert.Null(_readings.Decode(Ship(Instruments(speed: 1)))[GameReadings.HeartRate]);
        Assert.Equal(0, _readings.Decode(OnFoot(Vitals(health: (100, 100))))[GameReadings.HeartRate]);
    }

    [Fact]
    public void Decode_AGaugeWithAMaxOfZero_IsUnknown()
    {
        var values = _readings.Decode(OnFoot(Vitals(health: (0, 0), oxygen: null)));

        Assert.Null(values[GameReadings.Health]);
        Assert.Null(values[GameReadings.Oxygen]);
    }

    [Fact]
    public void Decode_AGaugeAtItsDefaultCurrent_IsZero()
    {
        // A current of 0 is left out of the frame, as the game leaves out a field at its default.
        var vitals = new ProtoWriter().Message(1, new ProtoWriter().Float(2, 100));

        Assert.Equal(0, _readings.Decode(OnFoot(vitals))[GameReadings.Health]);
    }

    [Fact]
    public void Decode_TheCountermeasures_AreTheAmountOfEachType()
    {
        var weapons = Weapons((Decoy, 6), (Noise, 3));

        var values = _readings.Decode(Seated(weapons));

        Assert.Equal(6, values[GameReadings.Decoys]);
        Assert.Equal(3, values[GameReadings.Noise]);
    }

    [Fact]
    public void Decode_ATypeThatIsNotThere_IsZeroWhileTheWeaponsAreSent()
    {
        var values = _readings.Decode(Seated(Weapons((Decoy, 4))));

        Assert.Equal(4, values[GameReadings.Decoys]);
        Assert.Equal(0, values[GameReadings.Noise]);
        Assert.Equal(0, _readings.Decode(Seated(Weapons()))[GameReadings.Decoys]);
    }

    [Fact]
    public void Decode_NoWeapons_MakesTheCountsUnknown()
    {
        var values = _readings.Decode(Ship(Instruments(speed: 1)));

        Assert.Null(values[GameReadings.Decoys]);
        Assert.Null(values[GameReadings.Noise]);
    }

    [Fact]
    public void Decode_FieldsTheAppDoesNotRead_AreSkipped()
    {
        var state = new ProtoWriter().String(1, "ship_made_up").Message(8, new ProtoWriter().Message(3, Instruments(speed: 9)));

        Assert.Equal(9, _readings.Decode(Frame(vehicleState: state))[GameReadings.Speed]);
    }

    [Fact]
    public void Decode_TheHullAndTheShields_AreReadFromA50Build()
    {
        var state = new ProtoWriter().Float(11, 0.8f).Message(10, new ProtoWriter().Float(1, 0.5f).Float(2, 1));

        var values = new TelemetryReadings(Schema50).Decode(Frame(vehicleState: state));

        Assert.Equal(0.8, values[GameReadings.Hull]!.Value, 6);
        Assert.Equal(0.5, values[GameReadings.Shields]);
    }

    [Fact]
    public void Decode_TheHullOnFoot_IsUnknown()
    {
        var values = new TelemetryReadings(Schema50).Decode(OnFoot(Vitals(health: (1, 1))));

        Assert.Null(values[GameReadings.Hull]);
        Assert.Null(values[GameReadings.Shields]);
    }

    [Fact]
    public void Decode_AValueOfTheWrongWireType_IsSkipped()
    {
        // The speed written as a varint, where the build says float.
        var instruments = new ProtoWriter().Varint(1, 7);

        Assert.Equal(0, _readings.Decode(Ship(instruments))[GameReadings.Speed]);
    }

    private static ProtoWriter Instruments(float? speed = null, float? fuel = null, float? boost = null, float? radar = null)
    {
        var instruments = new ProtoWriter();
        if (speed is { } s)
        {
            instruments.Float(1, s);
        }

        if (fuel is { } f)
        {
            instruments.Float(2, f);
        }

        if (boost is { } b)
        {
            instruments.Message(5, new ProtoWriter().Float(3, b));
        }

        if (radar is { } r)
        {
            instruments.Float(7, r);
        }

        return instruments;
    }

    private static ProtoWriter Vitals(
        (float Current, float Max)? health = null,
        (float Current, float Max)? oxygen = null,
        (float Current, float Max)? hunger = null,
        (float Current, float Max)? thirst = null)
    {
        var vitals = new ProtoWriter();
        var gauges = new[] { health, oxygen, hunger, thirst };
        for (var i = 0; i < gauges.Length; i++)
        {
            if (gauges[i] is { } gauge)
            {
                vitals.Message(i + 1, new ProtoWriter().Float(1, gauge.Current).Float(2, gauge.Max));
            }
        }

        return vitals;
    }

    private static ProtoWriter Weapons(params (int Type, uint Amount)[] countermeasures)
    {
        var weapons = new ProtoWriter().Message(1, new ProtoWriter().Bool(8, true));
        foreach (var (type, amount) in countermeasures)
        {
            weapons.Message(5, new ProtoWriter().Int32(1, type).Varint(2, amount));
        }

        return weapons;
    }

    private static byte[] Ship(ProtoWriter instruments) =>
        Frame(vehicleState: new ProtoWriter().Message(8, new ProtoWriter().Message(3, instruments)));

    private static byte[] Seated(ProtoWriter weapons) => Frame(vehicleState: new ProtoWriter().String(1, "ship_made_up"), weapons: weapons);

    private static byte[] OnFoot(ProtoWriter vitals) => Frame(vitals: vitals);


    private static byte[] Frame(ProtoWriter? vehicleState = null, ProtoWriter? weapons = null, ProtoWriter? vitals = null)
    {
        var frame = new ProtoWriter();
        if (vehicleState is not null)
        {
            frame.Message(3, new ProtoWriter().Message(2, vehicleState));
        }

        if (weapons is not null)
        {
            frame.Message(4, weapons);
        }

        if (vitals is not null)
        {
            frame.Message(6, new ProtoWriter().Message(1, vitals));
        }

        return frame.ToArray();
    }
}
