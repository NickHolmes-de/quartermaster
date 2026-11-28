using System.Globalization;
using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.GameState;

namespace Quartermaster.Game.Telemetry.Decoding;

/// <summary>
/// The signals a frame feeds, read with the running build's schema (docs/telemetry.md "What the App
/// Takes From It"). Each field is resolved by name once, when the decoder is made, so that a field the build
/// lacks is never claimed. It holds no state, so that any thread may decode with it.
/// </summary>
internal sealed class TelemetrySignals
{
    private const string Set = "true";
    private const string Missing = "false";

    private readonly List<Resolved> _fields = [];

    public TelemetrySignals(ProtoSchema schema)
    {
        foreach (var field in Table.Where(field => field.Confirmed))
        {
            if (Resolve(schema, field) is { } resolved)
            {
                _fields.Add(resolved);
            }
        }
    }

    /// <summary>
    /// The table of "What the App Takes From It": each signal, the path of its field from
    /// <c>TelemetryStreamResponse</c>, and the state of each value. An enum's value is named by the end of its
    /// name (<c>DEPLOYED</c> for <c>VEHICLE_COMPONENT_DEPLOYMENT_STATE_DEPLOYED</c>), a flag's by
    /// <c>true</c> (set) and <c>false</c> (missing).
    /// </summary>
    public static IReadOnlyList<TelemetryField> Table { get; } =
    [
        new(GameSignals.LandingGear, "vehicle.state.flight.state.gear", Deployment("down", "up")),
        new(GameSignals.Vtol, "vehicle.state.flight.state.vtol", Deployment("on", "off")),
        new(GameSignals.Power, "vehicle.state.power.powerplants", Flag("on", "off")),
        new(GameSignals.PowerShields, "vehicle.state.power.shield_generators", Flag("on", "off")),
        new(GameSignals.PowerThrusters, "vehicle.state.power.engines", Flag("on", "off"), Confirmed: false),
        new(GameSignals.PowerWeapons, "vehicle.state.power.weapons", Flag("on", "off"), Confirmed: false),
        new(GameSignals.Lights, "vehicle.state.lights_enabled", Flag("on", "off"), Confirmed: false),
        new(GameSignals.Gimbals, "weapons.settings.gimbals_locked", Flag("locked", "unlocked"), Confirmed: false),
        new(GameSignals.Decoupled, "vehicle.state.flight.settings.ifcs_coupled.active", Flag("off", "on"), Confirmed: false),
        new(GameSignals.MasterMode, "vehicle.state.master_mode.mode", new Dictionary<string, string> { ["NAVIGATION"] = "nav", ["SCM"] = "scm" }),
        new(GameSignals.Seat, "actor.state.locomotion", new Dictionary<string, string> { ["ON_FOOT"] = "on_foot", ["SEATED"] = "seated" }),
        new(
            GameSignals.OperatorMode,
            "actor.operator_mode",
            new Dictionary<string, string>
            {
                ["FLIGHT"] = "flight",
                ["COMBAT"] = "guns",
                ["MISSILE"] = "missile",
                ["TURRET"] = "turret",
                ["SCANNING"] = "scan",
                ["MINING"] = "mining",
                ["QUANTUM_NAVIGATION"] = "quantum",
                ["REFUEL"] = "refuel",
                ["SALVAGE"] = "salvage",
            }),
        .. GameSignals.WarningKeys.Select(key => new TelemetryField(
            GameSignals.Warning(key),
            "vehicle.state.annunciators." + key,
            new Dictionary<string, string>
            {
                ["OFF"] = "off",
                ["NOMINAL"] = "nominal",
                ["MINOR_ON"] = "minor",
                ["MINOR_FLASHING"] = "minor",
                ["MAJOR_ON"] = "major",
                ["MAJOR_FLASHING"] = "major",
            })),
    ];

    /// <summary>The signals this build's stream feeds.</summary>
    public IEnumerable<string> Signals => _fields.Select(resolved => resolved.Signal);

    /// <summary>
    /// The state of each signal whose part the frame sends. A signal whose part is not sent, such as the
    /// ship's on foot, is left out; a field missing inside a part that is sent is its default.
    /// </summary>
    public Dictionary<string, TelemetryState> Decode(ReadOnlySpan<byte> frame)
    {
        var states = new Dictionary<string, TelemetryState>(_fields.Count, StringComparer.Ordinal);
        foreach (var field in _fields)
        {
            if (TryRead(frame, field.Numbers, out var value))
            {
                states[field.Signal] = field.States.TryGetValue(value, out var state)
                    ? state
                    : new TelemetryState(null, value.ToString(CultureInfo.InvariantCulture));
            }
        }

        return states;
    }

    /// <summary>
    /// The varint at the path of field numbers; false when the first field, the part, is missing. A field
    /// missing further in, or the value itself, reads as 0. The last of repeated occurrences wins.
    /// </summary>
    private static bool TryRead(ReadOnlySpan<byte> data, int[] numbers, out ulong value)
    {
        value = 0;
        for (var depth = 0; depth < numbers.Length; depth++)
        {
            var last = depth == numbers.Length - 1;
            var found = false;
            ReadOnlySpan<byte> inner = default;
            var reader = new ProtoReader(data);
            while (reader.TryReadTag(out var number, out var wireType))
            {
                if (number == numbers[depth] && last && wireType == WireType.Varint)
                {
                    value = reader.ReadVarint();
                    found = true;
                }
                else if (number == numbers[depth] && !last && wireType == WireType.LengthDelimited)
                {
                    inner = reader.ReadBytes();
                    found = true;
                }
                else
                {
                    reader.Skip(wireType);
                }
            }

            if (!found)
            {
                return depth > 0;
            }

            data = inner;
        }

        return true;
    }

    private static Resolved? Resolve(ProtoSchema schema, TelemetryField field)
    {
        if (schema.FieldPath(TelemetryClient.FrameMessage, field.Path) is not { Count: > 1 } path
            || path.Any(part => part.Repeated))
        {
            return null;
        }

        var leaf = path[^1];
        var states = new Dictionary<ulong, TelemetryState>();
        if (leaf.Type == ProtoFieldType.Bool
            && field.States.TryGetValue(Set, out var set)
            && field.States.TryGetValue(Missing, out var missing))
        {
            states[0] = new TelemetryState(missing, Missing);
            states[1] = new TelemetryState(set, Set);
        }
        else if (leaf.Type == ProtoFieldType.Enum && leaf.TypeName is { } typeName && schema.Enum(typeName) is { } values)
        {
            foreach (var (name, number) in values.Values)
            {
                var state = field.States
                    .Where(pair => name == pair.Key || name.EndsWith("_" + pair.Key, StringComparison.Ordinal))
                    .Select(pair => pair.Value)
                    .FirstOrDefault();
                states[unchecked((ulong)(long)number)] = new TelemetryState(state, name);
            }
        }
        else
        {
            return null;
        }

        return new Resolved(field.Signal, [.. path.Select(part => part.Number)], states);
    }

    private static Dictionary<string, string> Deployment(string deployed, string retracted) => new()
    {
        ["DEPLOYED"] = deployed,
        ["RETRACTED"] = retracted,
        ["DEPLOYING"] = "deploying",
        ["RETRACTING"] = "retracting",
    };

    private static Dictionary<string, string> Flag(string set, string missing) => new() { [Set] = set, [Missing] = missing };

    /// <summary>A field of the table resolved in a schema: its field numbers, and the state of each value.</summary>
    private sealed record Resolved(string Signal, int[] Numbers, Dictionary<ulong, TelemetryState> States);
}

/// <summary>One signal's field in the stream.</summary>
/// <param name="Path">The dotted path of field names from <c>TelemetryStreamResponse</c>; its first field is the part.</param>
/// <param name="States">The state of each value the table names.</param>
/// <param name="Confirmed">False for a field not yet seen to follow its toggle, which is not claimed (#33).</param>
internal sealed record TelemetryField(string Signal, string Path, IReadOnlyDictionary<string, string> States, bool Confirmed = true);

/// <summary>A signal's value in a frame.</summary>
/// <param name="State">The signal's state; null for a value the table does not name.</param>
/// <param name="Value">The value as the stream names it, for the log: an enum's value name, or <c>true</c> or <c>false</c>.</param>
internal readonly record struct TelemetryState(string? State, string Value);
