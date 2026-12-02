using Quartermaster.Game.Telemetry.Protobuf;
using static Quartermaster.Tests.Game.Telemetry.Protobuf.Descriptors;

namespace Quartermaster.Tests.Game.Telemetry;

/// <summary>
/// A made-up schema with the paths of the fields the app takes, numbered as 4.10 LIVE numbers them but
/// without master mode, which that build lacks, and made-up frames written in it.
/// </summary>
internal static class Frames
{
    public const int Retracted = 1;
    public const int Deploying = 2;
    public const int Deployed = 3;

    public const int Nominal = 1;
    public const int Off = 2;
    public const int MinorFlashing = 3;
    public const int MajorOn = 6;

    public const int OnFoot = 1;
    public const int Eva = 2;
    public const int Seated = 3;

    public const int Pilot = 1;

    public const int Decoy = 1;
    public const int Noise = 2;

    private const string Package = ".sc.game.telemetry.v1.";

    public static ProtoSchema Schema { get; } = BuildSchema(fiveOh: false);

    /// <summary>The same schema with the fields only the 5.0 definitions have: the hull's health, the shields' level and the crime stat.</summary>
    public static ProtoSchema Schema50 { get; } = BuildSchema(fiveOh: true);

    /// <summary>The same schema with a second name for the seated state's number, as an enum with <c>allow_alias</c> has.</summary>
    public static ProtoSchema SchemaWithAlias { get; } = BuildSchema(fiveOh: false, aliased: true);

    /// <summary>
    /// A frame of a seated player, by default with the gear down, VTOL off, power and shields on, the
    /// gimbals locked and the warnings nominal. A null deployment or warning is left out, as the game leaves
    /// out a field at its default.
    /// </summary>
    public static byte[] InSeat(
        int? gear = Deployed,
        int? vtol = Retracted,
        bool power = true,
        bool shields = true,
        bool engines = true,
        int? prox = Nominal,
        int? pwr = Nominal) =>
        Frame(Seated, Vehicle(gear, vtol, power, shields, engines, prox, pwr), new ProtoWriter().Message(1, new ProtoWriter().Bool(8, true)));

    /// <summary>
    /// A frame with the fields the ledger keeps, all made up: the movement state, the crew role, the balance, and,
    /// with a ship, its class, landed flag, power and fuels. A null or false field is left out, as the game leaves
    /// out a field at its default. With <paramref name="ship"/> null there is no vehicle part.
    /// </summary>
    public static byte[] Play(
        int locomotion = Seated,
        int? role = Pilot,
        long? balance = null,
        string? ship = "AEGS_Example",
        bool landed = false,
        bool power = true,
        float? hydrogen = null,
        float? quantum = null,
        (string Title, string? Giver, int Done, int Total)? contract = null)
    {
        var frame = new ProtoWriter();
        if (ship is not null)
        {
            var instruments = new ProtoWriter();
            if (hydrogen is { } h)
            {
                instruments.Float(2, h);
            }

            if (quantum is { } q)
            {
                instruments.Float(3, q);
            }

            var flightState = new ProtoWriter();
            if (landed)
            {
                flightState.Bool(4, true);
            }

            var state = new ProtoWriter()
                .String(1, "instance_name_made_up")
                .String(3, ship)
                .Message(8, new ProtoWriter().Message(1, flightState).Message(3, instruments));
            if (power)
            {
                state.Message(9, new ProtoWriter().Bool(1, true));
            }

            frame.Message(3, new ProtoWriter().Message(2, state));
        }

        var actor = new ProtoWriter().Int32(1, locomotion);
        if (balance is { } b)
        {
            actor.Varint(2, unchecked((ulong)b));
        }

        if (role is { } r)
        {
            actor.Int32(4, r);
        }

        var actorFrame = new ProtoWriter().Message(2, actor);
        if (contract is { } tracked)
        {
            var message = new ProtoWriter().String(1, tracked.Title);
            if (tracked.Giver is not null)
            {
                message.String(2, tracked.Giver);
            }

            actorFrame.Message(7, message.Int32(3, tracked.Done).Int32(4, tracked.Total));
        }

        return frame.Message(6, actorFrame).ToArray();
    }

    /// <summary>A frame of a player on foot: no vehicle part, no weapons.</summary>
    public static byte[] OnFootFrame(int locomotion = OnFoot) => Frame(locomotion, vehicle: null, weapons: null);

    private static byte[] Frame(int locomotion, ProtoWriter? vehicle, ProtoWriter? weapons)
    {
        var frame = new ProtoWriter();
        if (vehicle is not null)
        {
            frame.Message(3, new ProtoWriter().Message(2, vehicle));
        }

        if (weapons is not null)
        {
            frame.Message(4, weapons);
        }

        // actor.state.locomotion, and a seat name the app does not read.
        frame.Message(6, new ProtoWriter().Message(2, new ProtoWriter().Int32(1, locomotion).String(3, "seat_made_up")));
        return frame.ToArray();
    }

    private static ProtoWriter Vehicle(int? gear, int? vtol, bool power, bool shields, bool engines, int? prox, int? pwr)
    {
        var state = new ProtoWriter().String(1, "ship_made_up");
        var annunciators = new ProtoWriter();
        if (pwr is { } p)
        {
            annunciators.Int32(1, p);
        }

        if (prox is { } x)
        {
            annunciators.Int32(8, x);
        }

        state.Message(7, annunciators);
        var flightState = new ProtoWriter();
        if (gear is { } g)
        {
            flightState.Int32(2, g);
        }

        if (vtol is { } v)
        {
            flightState.Int32(3, v);
        }

        state.Message(8, new ProtoWriter().Message(1, flightState));
        var powerState = new ProtoWriter();
        if (power)
        {
            powerState.Bool(1, true);
        }

        if (engines)
        {
            powerState.Bool(2, true);
        }

        if (shields)
        {
            powerState.Bool(8, true);
        }

        return state.Message(9, powerState);
    }

    private static ProtoSchema BuildSchema(bool fiveOh, bool aliased = false)
    {
        var file = FileDescriptor(
            "sc/game/telemetry/v1/api.proto",
            "sc.game.telemetry.v1",
            messages:
            [
                Message("TelemetryStreamRequest", []),
                Message(
                    "TelemetryStreamResponse",
                    [
                        Field("vehicle", 3, ProtoFieldType.TypeMessage, Package + "VehicleFrame"),
                        Field("weapons", 4, ProtoFieldType.TypeMessage, Package + "WeaponsFrame"),
                        Field("actor", 6, ProtoFieldType.TypeMessage, Package + "ActorFrame"),
                    ]),
                Message("VehicleFrame", [Field("state", 2, ProtoFieldType.TypeMessage, Package + "VehicleState")]),
                Message(
                    "VehicleState",
                    [
                        Field("name", 1, ProtoFieldType.TypeString),
                        Field("class_name", 3, ProtoFieldType.TypeString),
                        Field("lights_enabled", 5, ProtoFieldType.TypeBool),
                        Field("annunciators", 7, ProtoFieldType.TypeMessage, Package + "VehicleAnnunciator"),
                        Field("flight", 8, ProtoFieldType.TypeMessage, Package + "VehicleFlight"),
                        Field("power", 9, ProtoFieldType.TypeMessage, Package + "VehiclePowerState"),
                        .. fiveOh
                            ? [Field("shields", 10, ProtoFieldType.TypeMessage, Package + "VehicleShields"), Field("health", 11, ProtoFieldType.TypeFloat)]
                            : Array.Empty<ProtoWriter>(),
                    ]),
                Message("VehicleShields", [Field("level", 1, ProtoFieldType.TypeFloat), Field("faces", 2, ProtoFieldType.TypeFloat, repeated: true)]),
                Message(
                    "VehicleAnnunciator",
                    [
                        Field("pwr", 1, ProtoFieldType.TypeEnum, Package + "VehicleAnnunciator.AnnunciatorState"),
                        Field("prox", 8, ProtoFieldType.TypeEnum, Package + "VehicleAnnunciator.AnnunciatorState"),
                    ],
                    enums:
                    [
                        Enum(
                            "AnnunciatorState",
                            ("ANNUNCIATOR_STATE_UNSPECIFIED", 0),
                            ("ANNUNCIATOR_STATE_NOMINAL", Nominal),
                            ("ANNUNCIATOR_STATE_OFF", Off),
                            ("ANNUNCIATOR_STATE_MINOR_FLASHING", MinorFlashing),
                            ("ANNUNCIATOR_STATE_MINOR_ON", 4),
                            ("ANNUNCIATOR_STATE_MAJOR_FLASHING", 5),
                            ("ANNUNCIATOR_STATE_MAJOR_ON", MajorOn)),
                    ]),
                Message(
                    "VehicleFlight",
                    [
                        Field("state", 1, ProtoFieldType.TypeMessage, Package + "VehicleFlightState"),
                        Field("instruments", 3, ProtoFieldType.TypeMessage, Package + "VehicleFlightInstruments"),
                    ]),
                Message(
                    "VehicleFlightState",
                    [
                        Field("gear", 2, ProtoFieldType.TypeEnum, Package + "VehicleComponentDeploymentState"),
                        Field("vtol", 3, ProtoFieldType.TypeEnum, Package + "VehicleComponentDeploymentState"),
                        Field("is_landed", 4, ProtoFieldType.TypeBool),
                    ]),
                Message(
                    "VehicleFlightInstruments",
                    [
                        Field("speed", 1, ProtoFieldType.TypeFloat),
                        Field("hydrogen_fuel", 2, ProtoFieldType.TypeFloat),
                        Field("quantum_fuel", 3, ProtoFieldType.TypeFloat),
                        Field("boost", 5, ProtoFieldType.TypeMessage, Package + "VehicleThrusterBoost"),
                        Field("radar_altitude", 7, ProtoFieldType.TypeFloat),
                    ]),
                Message("VehicleThrusterBoost", [Field("engaged", 1, ProtoFieldType.TypeBool), Field("reserves", 3, ProtoFieldType.TypeFloat)]),
                Message(
                    "VehiclePowerState",
                    [
                        Field("powerplants", 1, ProtoFieldType.TypeBool),
                        Field("engines", 2, ProtoFieldType.TypeBool),
                        Field("shield_generators", 8, ProtoFieldType.TypeBool),
                    ]),
                Message(
                    "WeaponsFrame",
                    [
                        Field("settings", 1, ProtoFieldType.TypeMessage, Package + "WeaponsSettings"),
                        Field("countermeasures", 5, ProtoFieldType.TypeMessage, Package + "Countermeasures", repeated: true),
                    ]),
                Message(
                    "Countermeasures",
                    [
                        Field("type", 1, ProtoFieldType.TypeEnum, Package + "Countermeasures.CountermeasureType"),
                        Field("amount", 2, ProtoFieldType.TypeUInt32),
                    ],
                    enums:
                    [
                        Enum(
                            "CountermeasureType",
                            ("COUNTERMEASURE_TYPE_UNSPECIFIED", 0),
                            ("COUNTERMEASURE_TYPE_DECOY", Decoy),
                            ("COUNTERMEASURE_TYPE_NOISE", Noise)),
                    ]),
                Message("Gauge", [Field("current", 1, ProtoFieldType.TypeFloat), Field("max", 2, ProtoFieldType.TypeFloat)]),
                Message(
                    "ActorVitals",
                    [
                        Field("health", 1, ProtoFieldType.TypeMessage, Package + "Gauge"),
                        Field("oxygen", 2, ProtoFieldType.TypeMessage, Package + "Gauge"),
                        Field("hunger", 3, ProtoFieldType.TypeMessage, Package + "Gauge"),
                        Field("thirst", 4, ProtoFieldType.TypeMessage, Package + "Gauge"),
                        Field("body_temperature", 5, ProtoFieldType.TypeMessage, Package + "Gauge"),
                        Field("heart_rate", 7, ProtoFieldType.TypeFloat),
                    ]),
                Message(
                    "ActorEnvironment",
                    [
                        Field("external_temperature", 1, ProtoFieldType.TypeFloat),
                        Field("breathable_atmosphere", 2, ProtoFieldType.TypeBool),
                    ]),
                Message("WeaponsSettings", [Field("gimbals_locked", 8, ProtoFieldType.TypeBool)]),
                Message(
                    "TrackedContract",
                    [
                        Field("title", 1, ProtoFieldType.TypeString),
                        Field("giver", 2, ProtoFieldType.TypeString),
                        Field("objectives_done", 3, ProtoFieldType.TypeUInt32),
                        Field("objectives_total", 4, ProtoFieldType.TypeUInt32),
                    ]),
                Message(
                    "ActorFrame",
                    [
                        Field("vitals", 1, ProtoFieldType.TypeMessage, Package + "ActorVitals"),
                        Field("state", 2, ProtoFieldType.TypeMessage, Package + "ActorState"),
                        Field("environment", 3, ProtoFieldType.TypeMessage, Package + "ActorEnvironment"),
                        Field("tracked_contract", 7, ProtoFieldType.TypeMessage, Package + "TrackedContract"),
                        .. fiveOh ? [Field("crime_stat", 8, ProtoFieldType.TypeUInt32)] : Array.Empty<ProtoWriter>(),
                    ]),
                Message(
                    "ActorState",
                    [
                        Field("locomotion", 1, ProtoFieldType.TypeEnum, Package + "ActorLocomotionState"),
                        Field("uec_balance", 2, ProtoFieldType.TypeInt64),
                        Field("seat_name", 3, ProtoFieldType.TypeString),
                        Field("crew_role", 4, ProtoFieldType.TypeEnum, Package + "ActorCrewRole"),
                    ]),
            ],
            enums:
            [
                Enum(
                    "VehicleComponentDeploymentState",
                    ("VEHICLE_COMPONENT_DEPLOYMENT_STATE_UNSPECIFIED", 0),
                    ("VEHICLE_COMPONENT_DEPLOYMENT_STATE_RETRACTED", Retracted),
                    ("VEHICLE_COMPONENT_DEPLOYMENT_STATE_DEPLOYING", Deploying),
                    ("VEHICLE_COMPONENT_DEPLOYMENT_STATE_DEPLOYED", Deployed),
                    ("VEHICLE_COMPONENT_DEPLOYMENT_STATE_RETRACTING", 4)),
                Enum(
                    "ActorLocomotionState",
                    [
                        ("ACTOR_LOCOMOTION_STATE_UNSPECIFIED", 0),
                        ("ACTOR_LOCOMOTION_STATE_ON_FOOT", OnFoot),
                        ("ACTOR_LOCOMOTION_STATE_EVA", Eva),
                        ("ACTOR_LOCOMOTION_STATE_SEATED", Seated),
                        .. aliased ? [("ACTOR_LOCOMOTION_STATE_SITTING", Seated)] : Array.Empty<(string, int)>(),
                    ]),
                Enum(
                    "ActorCrewRole",
                    ("ACTOR_CREW_ROLE_UNSPECIFIED", 0),
                    ("ACTOR_CREW_ROLE_PILOT", Pilot),
                    ("ACTOR_CREW_ROLE_GUNNER", 2)),
            ],
            services:
            [
                Service(
                    "GameTelemetryService",
                    ("TelemetryStream", Package + "TelemetryStreamRequest", Package + "TelemetryStreamResponse", true)),
            ]);
        return new ProtoSchema([DescriptorDecoder.DecodeFile(file)]);
    }
}
