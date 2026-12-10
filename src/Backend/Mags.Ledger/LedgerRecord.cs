using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mags.Ledger;

/// <summary>
/// The kinds of record the ledger holds, by name (docs/ledger.md "The Raw Events").
/// </summary>
internal static class LedgerKinds
{
    public const string GameStart = "game.start";
    public const string GameStop = "game.stop";
    public const string AppStart = "app.start";
    public const string AppStop = "app.stop";
    public const string SessionStart = "session.start";
    public const string SessionInGame = "session.in_game";
    public const string SessionEnd = "session.end";
    public const string Telemetry = "telemetry";
    public const string Balance = "balance";
    public const string Seat = "seat";
    public const string ShipCalled = "ship.called";
    public const string Landing = "landing";
    public const string Power = "power";
    public const string Fuel = "fuel";
    public const string Zone = "zone";
    public const string Quantum = "quantum";
    public const string Contract = "contract";
    public const string Label = "label";
    public const string Purchase = "purchase";
    public const string Blueprint = "blueprint";
    public const string ShipLost = "ship.lost";
    public const string Kill = "kill";
    public const string Claim = "claim";

    /// <summary>The kinds the loader knows; a record of any other kind is set aside.</summary>
    public static IReadOnlySet<string> All { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        GameStart, GameStop, AppStart, AppStop, SessionStart, SessionInGame, SessionEnd, Telemetry, Balance, Seat,
        ShipCalled, Landing, Power, Fuel, Zone, Quantum, Contract, Label, Purchase, Blueprint, ShipLost, Kill, Claim,
    };
}

/// <summary>
/// One record of the ledger in its first format: the fields every record has, first and in this order, then the
/// fields of the kinds. A field the recorder doesn't know is null and never written, so that "not known" is
/// never mistaken for 0, false or empty (docs/ledger.md "The Principles"). A field added to a kind keeps the
/// format, and an older record reads it as null (docs/ledger.md "How the Format Changes").
/// </summary>
public sealed record LedgerRecord
{
    /// <summary>The format <see cref="LedgerRecord"/> reads and the writer writes.</summary>
    public const int CurrentFormat = 1;

    /// <summary>What the record is: one of <see cref="LedgerKinds"/>.</summary>
    [JsonConverter(typeof(LedgerNameConverter))]
    public required string Kind { get; init; }

    public int Format { get; init; } = CurrentFormat;

    /// <summary>When it happened, in UTC, to the millisecond.</summary>
    [JsonConverter(typeof(LedgerTimeConverter))]
    public required DateTimeOffset Time { get; init; }

    /// <summary>The game's version it came from, as <c>&lt;channel&gt; &lt;version&gt;</c> (DATA-12).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Game { get; init; }

    /// <summary>The session it belongs to: the time of the session's join. Null outside a session.</summary>
    [JsonConverter(typeof(LedgerNullableTimeConverter))]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Session { get; init; }

    /// <summary>The context at that moment. Null outside a session.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LedgerContext? At { get; init; }

    /// <summary><c>game.start</c>: the channel.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Channel { get; init; }

    /// <summary><c>game.start</c>: the executable's version.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Version { get; init; }

    /// <summary><c>game.start</c>: the log's build.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Build { get; init; }

    /// <summary><c>game.stop</c>: true when <c>&lt;SystemQuit&gt;</c> came first, false for a game that ended without it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Quit { get; init; }

    /// <summary><c>telemetry</c>: <c>up</c> or <c>down</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? State { get; init; }

    /// <summary><c>session.in_game</c>: the place the loading screen named.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Spawn { get; init; }

    /// <summary><c>session.end</c>: <see cref="SessionEnds"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? How { get; init; }

    /// <summary><c>zone</c>: <see cref="Zones"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? Zone { get; init; }

    /// <summary><c>balance</c>: the balance in aUEC.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? Value { get; init; }

    /// <summary><c>quantum</c>: the destination, when the source names it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Destination { get; init; }

    /// <summary><c>fuel</c>: why it was written, <see cref="FuelReasons"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? Why { get; init; }

    /// <summary><c>contract</c>: the contract's title, as the game names it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Title { get; init; }

    /// <summary><c>contract</c>: the faction that issued it, as the game names it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Issuer { get; init; }

    /// <summary><c>contract</c>: the objectives done and their total.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LedgerObjectives? Objectives { get; init; }

    /// <summary><c>contract</c>: where it came from, <see cref="ContractSources"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? Source { get; init; }

    /// <summary><c>contract</c>: the contract's ID where the source gives one, only to pair its records.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Contract { get; init; }

    /// <summary>
    /// <c>contract</c> from the log: the contract's definition, such as <c>InterSec_Bounty_Nyx_Hard</c>, from which its
    /// giver and difficulty are derived at load (docs/ledger-runs.md "A Contract's Faction").
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Definition { get; init; }

    /// <summary><c>contract</c> from the log: the definition's ID, which names its faction in the universe's store (docs/ledger-runs.md "A Contract's Faction").</summary>
    [JsonPropertyName("definition_id")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DefinitionId { get; init; }

    /// <summary><c>label</c>: what the answer is for, <see cref="LabelFor"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? For { get; init; }

    /// <summary><c>label</c> for an entry: the entry's time, the <c>time</c> of its later <c>balance</c> record.</summary>
    [JsonConverter(typeof(LedgerNullableTimeConverter))]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Entry { get; init; }

    /// <summary><c>label</c> for an entry: its amount, so that a label is never applied to another entry.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? Amount { get; init; }

    /// <summary><c>label</c> for a kind of entry: the fields of the kind.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LedgerMatch? Match { get; init; }

    /// <summary><c>label</c>: <see cref="LabelPlaces"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? Place { get; init; }

    /// <summary><c>label</c> for <c>run</c>: <see cref="Activities"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? Activity { get; init; }

    /// <summary><c>label</c> for <c>run</c>: <see cref="RunParts"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? Part { get; init; }

    /// <summary><c>label</c> for <c>running</c>: <see cref="RunningCosts"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? Cost { get; init; }

    /// <summary><c>purchase</c>: the shop's internal name, as the game writes it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Shop { get; init; }

    /// <summary>
    /// <c>purchase</c>: the item's class name, which names its record in the game's archive; <c>blueprint</c>: the item's
    /// display name, as the notification gives it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Item { get; init; }

    /// <summary><c>purchase</c>: how many, a whole number.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Quantity { get; init; }

    /// <summary>
    /// <c>purchase</c>: the price the client sent, as the decimal the game wrote, the unit's or the whole purchase's; the
    /// price is worked out at load (docs/ledger.md "A Purchase's Price").
    /// </summary>
    [JsonPropertyName("client_price")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ClientPrice { get; init; }

    /// <summary><c>ship.lost</c> and <c>kill</c>: the ship's class, apart from the context's ship, which the player may not be in.</summary>
    [JsonPropertyName("class")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ShipClass { get; init; }

    /// <summary><c>ship.lost</c>: why, as the game names it (<c>Combat</c>, <c>Collision</c>, <c>SelfDestruct</c>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Reason { get; init; }

    /// <summary>A time as the ledger holds it: in UTC, to the millisecond.</summary>
    public static DateTimeOffset ToLedgerTime(DateTimeOffset time) =>
        new(time.UtcTicks - (time.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);

    /// <summary>A <c>label</c> record that gives one entry <paramref name="answer"/>, made at <paramref name="time"/> (docs/ledger-runs.md "A Label").</summary>
    public static LedgerRecord Label(DateTimeOffset time, LabelAnswer answer, LedgerEntry entry) =>
        Label(time, answer) with { For = LabelFor.Entry, Entry = entry.Time, Amount = entry.Amount };

    /// <summary>A <c>label</c> record that gives a kind of entry <paramref name="answer"/>, made at <paramref name="time"/> (docs/ledger-runs.md "A Label").</summary>
    public static LedgerRecord Label(DateTimeOffset time, LabelAnswer answer, EntryKind kind) =>
        Label(time, answer) with { For = LabelFor.Kind, Match = kind.ToMatch() };

    private static LedgerRecord Label(DateTimeOffset time, LabelAnswer answer) => new()
    {
        Kind = LedgerKinds.Label,
        Time = ToLedgerTime(time),
        Place = answer.Place,
        Activity = answer.Activity,
        Part = answer.Part,
        Cost = answer.Cost,
    };
}

/// <summary>What a <c>label</c> is for.</summary>
internal static class LabelFor
{
    public const string Kind = "kind";
    public const string Entry = "entry";
}

/// <summary>Why a <c>fuel</c> record is written.</summary>
internal static class FuelReasons
{
    public const string Refill = "refill";
}

/// <summary>The states a <c>contract</c> record has (docs/ledger-runs.md "A Contract").</summary>
internal static class ContractStates
{
    public const string Taken = "taken";
    public const string Completed = "completed";
    public const string Failed = "failed";
    public const string Abandoned = "abandoned";

    /// <summary>An end of no known kind.</summary>
    public const string Ended = "ended";

    /// <summary>From the stream, on 5.0.</summary>
    public const string Tracked = "tracked";

    /// <summary>From the stream, on 5.0.</summary>
    public const string Untracked = "untracked";
}

/// <summary>A context's <c>armistice</c> and <c>monitored</c>, the app's own words.</summary>
internal static class ZoneStates
{
    public const string Inside = "inside";
    public const string Outside = "outside";
}

/// <summary>The operator modes of a context's <c>mode</c> (5.0) that the rules read, as the game names them.</summary>
internal static class Modes
{
    public const string Refuel = "REFUEL";
}

/// <summary>Where a <c>contract</c> record came from.</summary>
internal static class ContractSources
{
    public const string Log = "log";
    public const string Telemetry = "telemetry";
}

/// <summary>The kinds of zone a <c>zone</c> record is about.</summary>
internal static class Zones
{
    public const string Armistice = "armistice";
    public const string Monitored = "monitored";
    public const string Jurisdiction = "jurisdiction";
}

/// <summary>The states a <c>telemetry</c> record has.</summary>
internal static class TelemetryStates
{
    public const string Up = "up";
    public const string Down = "down";
}

/// <summary>The states a <c>quantum</c> record from <c>Game.log</c> has.</summary>
internal static class QuantumStates
{
    public const string Targeted = "targeted";
    public const string Arrived = "arrived";
}

/// <summary>
/// The ledger's JSON, generated at build time so that no reflection is needed under NativeAOT (docs/ledger.md "The File").
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LedgerRecord))]
internal sealed partial class LedgerJsonContext : JsonSerializerContext;

/// <summary>Writes and reads a time as <c>2026-01-01T12:00:45.000Z</c>.</summary>
internal sealed class LedgerTimeConverter : JsonConverter<DateTimeOffset>
{
    private const string Format = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    /// <summary>Room for a time as written, 24 characters, and for one escaped in the file by another writer.</summary>
    private const int Longest = 64;

    /// <summary>Parses the time from a stack buffer, so that no string is made for it.</summary>
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("A time is missing.");
        }

        var length = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        if (length > Longest)
        {
            throw new JsonException("A time is too long.");
        }

        Span<char> text = stackalloc char[Longest];
        var count = reader.CopyString(text);
        return DateTimeOffset.ParseExact(
            text[..count],
            Format,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal);
    }

    /// <summary>Formats the time into a stack buffer as UTF-8, so that no string is made for it.</summary>
    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
    {
        Span<byte> text = stackalloc byte[Longest];
        if (!value.UtcDateTime.TryFormat(text, out var written, Format, System.Globalization.CultureInfo.InvariantCulture))
        {
            throw new JsonException("A time can't be written.");
        }

        writer.WriteStringValue(text[..written]);
    }
}

/// <summary>
/// Reads a field whose values are a closed set (<c>kind</c>, <c>state</c>, <c>seat</c> and the rest): a value the app
/// names is the app's own <c>const</c> string, so that reading the ledger makes no string for it and holds no
/// duplicates; any other value is decoded as usual. It writes as the default does.
/// </summary>
internal sealed class LedgerNameConverter : JsonConverter<string>
{
    /// <summary>Every value the app names, with its UTF-8.</summary>
    private static readonly (byte[] Utf8, string Text)[] Known = Names(
        LedgerKinds.All,
        [
            TelemetryStates.Up, TelemetryStates.Down,
            ContractStates.Taken, ContractStates.Completed, ContractStates.Failed, ContractStates.Abandoned,
            ContractStates.Ended, ContractStates.Tracked, ContractStates.Untracked,
            QuantumStates.Targeted, QuantumStates.Arrived,
            SessionEnds.Left, SessionEnds.Quit, SessionEnds.GameStopped,
            Zones.Armistice, Zones.Monitored, Zones.Jurisdiction,
            FuelReasons.Refill,
            ContractSources.Log, ContractSources.Telemetry,
            LabelFor.Kind, LabelFor.Entry,
            LabelPlaces.Run, LabelPlaces.Running, LabelPlaces.Apart,
            .. Activities.All,
            RunParts.Earning, RunParts.Cost, RunParts.Refining,
            RunningCosts.Fuel, RunningCosts.Ammunition, RunningCosts.Repair, RunningCosts.Unknown,
            Seats.Seated, Seats.OnFoot, CrewRoles.Pilot,
            ZoneStates.Inside, ZoneStates.Outside,
            Modes.Refuel,
        ]);

    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && !reader.HasValueSequence && !reader.ValueIsEscaped)
        {
            var value = reader.ValueSpan;
            foreach (var (utf8, text) in Known)
            {
                if (value.SequenceEqual(utf8))
                {
                    return text;
                }
            }
        }

        return reader.GetString();
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);

    private static (byte[] Utf8, string Text)[] Names(IEnumerable<string> kinds, IEnumerable<string> others) =>
        [.. kinds.Concat(others).Distinct(StringComparer.Ordinal).Select(name => (System.Text.Encoding.UTF8.GetBytes(name), name))];
}

/// <summary>The same for a time that may be left out.</summary>
internal sealed class LedgerNullableTimeConverter : JsonConverter<DateTimeOffset?>
{
    private readonly LedgerTimeConverter _inner = new();

    public override DateTimeOffset? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.Null ? null : _inner.Read(ref reader, typeToConvert, options);

    public override void Write(Utf8JsonWriter writer, DateTimeOffset? value, JsonSerializerOptions options)
    {
        if (value is { } time)
        {
            _inner.Write(writer, time, options);
        }
        else
        {
            writer.WriteNullValue();
        }
    }
}
