using System.Text.Json;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.Voice;

/// <summary>Stands in for the Messages API: answers each request with the next made-up response, and keeps the requests.</summary>
internal sealed class FakeLlmClient : ILlmClient
{
    public Queue<Func<LlmRequest, Action<string>?, CancellationToken, Task<LlmResponse>>> Responses { get; } = new();

    public List<LlmRequest> Requests { get; } = [];

    public List<string> Keys { get; } = [];

    public Task<LlmResponse> SendAsync(LlmRequest request, string key, Action<string>? text, CancellationToken cancellation)
    {
        Requests.Add(request);
        Keys.Add(key);
        return Responses.TryDequeue(out var next) ? next(request, text, cancellation) : throw new LlmException(LlmFailure.Failed, 500);
    }

    /// <summary>Answers with text, streamed in two pieces.</summary>
    public void Answer(string text) => Responses.Enqueue((_, stream, _) =>
    {
        var half = text.Length / 2;
        stream?.Invoke(text[..half]);
        stream?.Invoke(text[half..]);
        return Task.FromResult(new LlmResponse([new TextBlock(text)], "end_turn", 100, 20));
    });

    /// <summary>
    /// Answers with text streamed in two pieces, the first up to and with its first sentence's stop and space, and calls
    /// <paramref name="between"/> between them, so that a test can see what was spoken before the response ended.
    /// </summary>
    public void Answer(string text, Action between) => Responses.Enqueue((_, stream, _) =>
    {
        var cut = text.IndexOf(". ", StringComparison.Ordinal) + 2;
        stream?.Invoke(text[..cut]);
        between();
        stream?.Invoke(text[cut..]);
        return Task.FromResult(new LlmResponse([new TextBlock(text)], "end_turn", 100, 20));
    });

    /// <summary>Answers with text streamed whole, then tool calls, each a name and its input as JSON.</summary>
    public void TextThenCall(string text, params (string Name, string Input)[] calls) => Responses.Enqueue((_, stream, _) =>
    {
        stream?.Invoke(text);
        return Task.FromResult(new LlmResponse(
            [new TextBlock(text), .. calls.Select((c, i) => (LlmBlock)new ToolUseBlock($"toolu_{i}", c.Name, JsonElement.Parse(c.Input)))],
            "tool_use",
            100,
            20));
    });

    /// <summary>Answers with tool calls, each a name and its input as JSON.</summary>
    public void Call(params (string Name, string Input)[] calls) => Responses.Enqueue((_, _, _) =>
        Task.FromResult(new LlmResponse(
            [.. calls.Select((c, i) => (LlmBlock)new ToolUseBlock($"toolu_{i}", c.Name, JsonElement.Parse(c.Input)))],
            "tool_use",
            100,
            20)));

    /// <summary>Fails the next request.</summary>
    public void Fail(LlmFailure failure, int? status = null) => Responses.Enqueue((_, _, _) => throw new LlmException(failure, status));

    /// <summary>Waits until the request's token is cancelled, as a request that never answers.</summary>
    public void Hang() => Responses.Enqueue(async (_, _, cancellation) =>
    {
        await Task.Delay(Timeout.Infinite, cancellation);
        throw new InvalidOperationException();
    });
}

/// <summary>Stands in for the game's readings: a made-up result, each call kept.</summary>
internal sealed class FakeGameReadings : IGameReadings
{
    public List<string> Calls { get; } = [];

    public EnduranceResult Hydrogen { get; set; } = new(GameName.Of("Cutlass Black"), "40%", "23 minutes", null);

    public Task<EnduranceResult> HydrogenAsync(CancellationToken cancellation)
    {
        Calls.Add("hydrogen_at_this_burn");
        return Task.FromResult(Hydrogen);
    }

    public PlayerStatusResult Player { get; set; } = new(
        Health: new("82%", null),
        Food: new("18%", "low"),
        HeartRate: new("78 beats a minute", "normal"),
        Breathable: StatusField.State("no"),
        CrimeStat: StatusField.Unknown);

    public Task<PlayerStatusResult> PlayerStatusAsync(CancellationToken cancellation)
    {
        Calls.Add("player_status");
        return Task.FromResult(Player);
    }

    public ShipStatusResult Ship { get; set; } = new(
        Ship: GameName.Of("Cutlass Black"),
        Power: StatusField.State("on"),
        Gear: StatusField.State("up"),
        Warnings: [new ShipWarning("shields", "major")],
        Count: "1",
        Hydrogen: new("40%", null),
        Quantum: StatusField.Unknown,
        Hull: StatusField.Unknown);

    public Task<ShipStatusResult> ShipStatusAsync(CancellationToken cancellation)
    {
        Calls.Add("ship_status");
        return Task.FromResult(Ship);
    }

    /// <summary>What the state note's read gives; nothing, all well, by default.</summary>
    public IReadOnlyList<StateNoteItem> Note { get; set; } = [];

    /// <summary>The situation the same read gives; none by default.</summary>
    public Situation? Situation { get; set; }

    /// <summary>Thrown by the state note's read, when set.</summary>
    public Exception? NoteFails { get; set; }

    /// <summary>How many times the state note was read.</summary>
    public int NoteReads { get; private set; }

    public Task<StateNow> StateNoteAsync(CancellationToken cancellation)
    {
        NoteReads++;
        return NoteFails is { } failure ? Task.FromException<StateNow>(failure) : Task.FromResult(new StateNow(Note, Situation));
    }
}

/// <summary>Stands in for the store of places' queries: made-up results, each call kept.</summary>
internal sealed class FakePlaceQueries : IPlaceQueries
{
    public List<string> Calls { get; } = [];

    public WhereIsResult Where { get; set; } = new(GameName.Of("Everus Harbor"), [new(GameName.Of("Lorville"), "city", GameName.Of("Hurston"), GameName.Of("Stanton"), ["vehicle_services", "medical"], "1,700 km", null)], null);

    public NearestResult Near { get; set; } = new(["vehicle_services"], null, GameName.Of("Everus Harbor"), [new(GameName.Of("Lorville"), "city", GameName.Of("Hurston"), GameName.Of("Stanton"), ["vehicle_services"], null, GameName.Of("Hurston"))], null);

    public WhereIsResult WhereIs(string place)
    {
        Calls.Add($"where_is {place}");
        return Where;
    }

    public NearestResult Nearest(IReadOnlyList<string> services, string? kind, string? near = null)
    {
        var call = $"nearest {string.Join("+", services)}";
        call += kind is null ? "" : $" kind {kind}";
        call += near is null ? "" : $" near {near}";
        Calls.Add(call);
        return Near;
    }

    public DistanceResult Apart { get; set; } = new(
        new(GameName.Of("Lorville"), "city", GameName.Of("Hurston"), GameName.Of("Stanton"), ["vehicle_services"], null, null),
        new(GameName.Of("Orison"), "city", GameName.Of("Crusader"), GameName.Of("Stanton"), ["vehicle_services"], null, null),
        "32 million km",
        null,
        null);

    public DistanceResult Distance(string? first, string second)
    {
        Calls.Add(first is null ? $"distance here {second}" : $"distance {first} {second}");
        return Apart;
    }

    public PlacesAtResult Under { get; set; } = new(
        new(GameName.Of("Hurston"), "planet", null, GameName.Of("Stanton"), [], null, null),
        "station",
        null,
        [new(GameName.Of("Everus Harbor"), "station", null), new(GameName.Of("HUR-L1 Green Glade Station"), "station", GameName.Of("Stanton"))],
        null,
        null);

    public WhereAmIResult Here { get; set; } = new(new(GameName.Of("Everus Harbor"), "station", GameName.Of("Hurston"), GameName.Of("Stanton"), ["docking"], null, null, "A made-up station."), GameName.Of("UEE"), null);

    public WhereAmIResult WhereAmI()
    {
        Calls.Add("where_am_i");
        return Here;
    }

    public PlacesAtResult PlacesAt(string body, string? kind, string? service)
    {
        Calls.Add($"places_at {body} {kind ?? "any"} {service ?? "any"}");
        return Under;
    }
}

/// <summary>
/// Stands in for the store's <c>query</c>: one made-up result for every SQL, each SQL kept. Its values and names are
/// allowed as <see cref="StoreQueryTool"/>'s are: every value sent and the count, and the names from the game.
/// </summary>
internal sealed class FakeStoreQueries : IStoreQueries
{
    public List<string> Calls { get; } = [];

    /// <summary>The result's columns.</summary>
    public string[] Columns { get; set; } = ["activity", "profit_auec", "rate_per_hour"];

    /// <summary>The result's rows, each value as the result writes it.</summary>
    public string[][] Rows { get; set; } = [["mining", "41,000", "16,400"]];

    /// <summary>The names from the game the result holds, which the number check reads as names.</summary>
    public string[] Names { get; set; } = [];

    public Task<StoreQueryRun> RunAsync(string sql, CancellationToken cancellation)
    {
        Calls.Add(sql);
        var count = Rows.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteStartArray("columns");
            foreach (var column in Columns)
            {
                json.WriteStringValue(column);
            }

            json.WriteEndArray();
            json.WriteStartArray("rows");
            foreach (var row in Rows)
            {
                json.WriteStartArray();
                foreach (var value in row)
                {
                    json.WriteStringValue(value);
                }

                json.WriteEndArray();
            }

            json.WriteEndArray();
            json.WriteString("count", count);
            json.WriteEndObject();
        }

        return Task.FromResult(new StoreQueryRun(sql, buffer.WrittenMemory.ToArray(), Names, [.. Rows.SelectMany(r => r), count], null, TimeSpan.Zero));
    }
}
