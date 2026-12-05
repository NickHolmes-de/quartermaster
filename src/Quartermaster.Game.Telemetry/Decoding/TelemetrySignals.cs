using System.Globalization;
using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.GameState;

namespace Quartermaster.Game.Telemetry.Decoding;

/// <summary>
/// The signals a frame feeds, read with the running build's schema (docs/telemetry-signals.md "What the App
/// Takes From It"). Each field is resolved by name once, when the decoder is made, so that a field the build
/// lacks is never claimed. Its fields are registered in a <see cref="FrameTree"/>, so that one walk of a frame
/// feeds it with the other decoders, and it reads their values from the walk (docs/telemetry-stream.md "The Feed").
/// </summary>
internal sealed class TelemetrySignals
{
    private const string Set = "true";
    private const string Missing = "false";

    private readonly FrameTree _tree;
    private readonly List<Resolved> _fields = [];
    private readonly string[] _names;

    /// <summary>A decoder with a tree of its own, which walks a frame for it alone.</summary>
    public TelemetrySignals(ProtoSchema schema)
        : this(schema, new FrameTree(schema))
    {
    }

    /// <summary>A decoder whose fields are registered in <paramref name="tree"/>, which is not yet walked.</summary>
    public TelemetrySignals(ProtoSchema schema, FrameTree tree)
        : this(schema, tree, Table)
    {
    }

    /// <summary>A decoder of the fields of <paramref name="table"/> in place of <see cref="Table"/>, with a tree of its own.</summary>
    internal TelemetrySignals(ProtoSchema schema, IReadOnlyList<TelemetryField> table)
        : this(schema, new FrameTree(schema), table)
    {
    }

    private TelemetrySignals(ProtoSchema schema, FrameTree tree, IReadOnlyList<TelemetryField> table)
    {
        _tree = tree;
        foreach (var field in table.Where(field => field.Confirmed))
        {
            if (Resolve(schema, tree, field) is { } resolved)
            {
                _fields.Add(resolved);
            }
        }

        _names = [.. _fields.Select(resolved => resolved.Signal)];
    }

    /// <summary>
    /// The table of "What the App Takes From It": each signal, the path of its field from
    /// <c>TelemetryStreamResponse</c>, and the state of each value. An enum's value is named by its whole name after the
    /// prefix the enum's names share (<c>DEPLOYED</c> for <c>VEHICLE_COMPONENT_DEPLOYMENT_STATE_DEPLOYED</c>), a flag's by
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
        new(GameSignals.Breathable, "actor.environment.breathable_atmosphere", Flag("yes", "no"), OwnPart: true),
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

    /// <summary>The signals this build's stream feeds, in the order <see cref="Read"/> gives their states.</summary>
    public IReadOnlyList<string> Signals => _names;

    /// <summary>
    /// The state of each signal whose part a frame sends, walked alone. A signal whose part is not sent, such as the
    /// ship's on foot, is left out; a field missing inside a part that is sent is its default.
    /// </summary>
    public Dictionary<string, TelemetryState> Decode(ReadOnlySpan<byte> frame)
    {
        var states = new TelemetryState?[_names.Length];
        Read(_tree.Walk(frame), states);
        return ByName(states);
    }

    /// <summary>
    /// Writes each signal's state into <paramref name="states"/>, indexed like <see cref="Signals"/>: null for a signal
    /// whose part the frame does not send.
    /// </summary>
    public void Read(FrameValues values, Span<TelemetryState?> states)
    {
        for (var i = 0; i < _fields.Count; i++)
        {
            // The part missing leaves the signal out; a field missing further in, or the value itself, reads as 0.
            var field = _fields[i];
            if (!(field.OwnPart ? values.Entered(field.Node) : values.Sent(field.Node)))
            {
                states[i] = null;
                continue;
            }

            var value = values.Varint(field.Slot);
            states[i] = field.States.TryGetValue(value, out var state)
                ? state
                : new TelemetryState(null, value.ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>The states <see cref="Read"/> gave, by signal, without the signals left out: what the source takes.</summary>
    public Dictionary<string, TelemetryState> ByName(ReadOnlySpan<TelemetryState?> states)
    {
        var byName = new Dictionary<string, TelemetryState>(_names.Length, StringComparer.Ordinal);
        for (var i = 0; i < _names.Length; i++)
        {
            if (states[i] is { } state)
            {
                byName[_names[i]] = state;
            }
        }

        return byName;
    }

    private static Resolved? Resolve(ProtoSchema schema, FrameTree tree, TelemetryField field)
    {
        if (schema.FieldPath(TelemetryClient.FrameMessage, field.Path) is not { Count: > 1 } path
            || path.Any(part => part.Repeated))
        {
            return null;
        }

        var leaf = path[^1];
        var states = new Dictionary<ulong, TelemetryState>();
        if (leaf.Type == ProtoFieldType.TypeBool
            && field.States.TryGetValue(Set, out var set)
            && field.States.TryGetValue(Missing, out var missing))
        {
            states[0] = new TelemetryState(missing, Missing);
            states[1] = new TelemetryState(set, Set);
        }
        else if (leaf.Type == ProtoFieldType.TypeEnum && leaf.TypeName is { } typeName && schema.Enum(typeName) is { } values)
        {
            // A value is matched by its whole name after the prefix the enum's names share, never by how it ends, so that
            // two names that end alike (MINOR_ON and ON) can't both match and the table's order decides nothing.
            var prefix = EnumNames.CommonPrefixLength(values.Values);
            foreach (var (name, number) in values.Values)
            {
                states[unchecked((ulong)(long)number)] = new TelemetryState(field.States.GetValueOrDefault(name[prefix..]), name);
            }
        }
        else
        {
            return null;
        }

        var node = tree.Node(FrameTree.ParentNumbers(path, stackalloc int[path.Count - 1]));
        return new Resolved(field.Signal, node, tree.Varint(node, leaf.Number), states, field.OwnPart);
    }

    private static Dictionary<string, string> Deployment(string deployed, string retracted) => new()
    {
        ["DEPLOYED"] = deployed,
        ["RETRACTED"] = retracted,
        ["DEPLOYING"] = "deploying",
        ["RETRACTING"] = "retracting",
    };

    private static Dictionary<string, string> Flag(string set, string missing) => new() { [Set] = set, [Missing] = missing };

    /// <summary>
    /// A field of the table resolved in a schema: the tree's node of the message that holds it, its varint's slot, and
    /// the state of each value, and whether that message must itself be sent.
    /// </summary>
    private sealed record Resolved(string Signal, int Node, int Slot, Dictionary<ulong, TelemetryState> States, bool OwnPart);
}

/// <summary>One signal's field in the stream.</summary>
/// <param name="Path">The dotted path of field names from <c>TelemetryStreamResponse</c>; its first field is the part.</param>
/// <param name="States">The state of each value the table names.</param>
/// <param name="Confirmed">False for a field not yet seen to follow its toggle, which is not claimed (#33).</param>
/// <param name="OwnPart">Whether the message that holds the field counts as its part, so that the signal is left out
/// while that message is not sent, as for <c>actor.environment</c>, and not only while the top part is not.</param>
internal sealed record TelemetryField(
    string Signal,
    string Path,
    IReadOnlyDictionary<string, string> States,
    bool Confirmed = true,
    bool OwnPart = false);

/// <summary>A signal's value in a frame.</summary>
/// <param name="State">The signal's state; null for a value the table does not name.</param>
/// <param name="Value">The value as the stream names it, for the log: an enum's value name, or <c>true</c> or <c>false</c>.</param>
internal readonly record struct TelemetryState(string? State, string Value);
