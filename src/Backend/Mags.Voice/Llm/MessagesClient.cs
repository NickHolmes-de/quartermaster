using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Mags.Voice.Llm;

/// <summary>
/// Anthropic's Messages API, called with .NET's own <c>HttpClient</c> and no SDK (ADR 0012): over HTTPS to the host
/// named here, never one from the settings, with redirects off and Windows' certificate checks on, and the key in
/// <c>x-api-key</c> (CLOUD-1). The <c>anthropic-version</c> header is pinned here. Nothing retries (CLOUD-3). The
/// request is written by hand with <see cref="Utf8JsonWriter"/>, its tool results being JSON from the allow-list's
/// context, and one larger than <see cref="LargestRequest"/> is not sent. The response is streamed as server-sent
/// events, read line by line, and refused past <see cref="LargestResponse"/> (CLOUD-9).
/// </summary>
public sealed class MessagesClient : ILlmClient, IDisposable
{
    /// <summary>The only host the key is sent to.</summary>
    public static readonly Uri Endpoint = new("https://api.anthropic.com/v1/messages");

    /// <summary>The API's version, moved only by a change of its own.</summary>
    public const string ApiVersion = "2023-06-01";

    /// <summary>The largest request the code sends.</summary>
    public const int LargestRequest = 48 * 1024;

    /// <summary>The largest response it reads, streamed or not.</summary>
    public const int LargestResponse = 256 * 1024;

    private readonly HttpClient _http;

    public MessagesClient()
        : this(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = true })
    {
    }

    /// <summary>With the handler a test stands in for the network with.</summary>
    public MessagesClient(HttpMessageHandler handler) =>
        _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };

    public void Dispose() => _http.Dispose();

    public async Task<LlmResponse> SendAsync(LlmRequest request, string key, Action<string>? text, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(key);
        var body = Write(request);
        if (body.Length > LargestRequest)
        {
            throw new LlmException(LlmFailure.TooLarge);
        }

        // Sent from the writer's own buffer, with no copy of it.
        using var message = new HttpRequestMessage(HttpMethod.Post, Endpoint) { Content = new ReadOnlyMemoryContent(body) };
        message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        message.Headers.Add("x-api-key", key);
        message.Headers.Add("anthropic-version", ApiVersion);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            throw new LlmException(LlmFailure.Unreachable);
        }

        using (response)
        {
            var status = (int)response.StatusCode;
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new LlmException(LlmFailure.KeyRefused, status);
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new LlmException(LlmFailure.Failed, status);
            }

            if (response.Content.Headers.ContentLength > LargestResponse)
            {
                throw new LlmException(LlmFailure.TooLarge, status);
            }

            var stream = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                try
                {
                    return await ReadEventsAsync(stream, text, cancellation).ConfigureAwait(false);
                }
                catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or IOException)
                {
                    throw new LlmException(LlmFailure.Failed, status);
                }
            }
        }
    }

    /// <summary>
    /// The request's JSON, written by hand so that only what is named here goes into it, its property names as UTF-8
    /// literals; the buffer it is written to, which is sent as it is.
    /// </summary>
    internal static ReadOnlyMemory<byte> Write(LlmRequest request)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("model"u8, request.Model);
            json.WriteNumber("max_tokens"u8, request.MaxTokens);
            json.WriteStartObject("thinking"u8);
            json.WriteString("type"u8, request.Thinking == LlmThinking.AdaptiveLow ? "adaptive" : LlmModels.ThinkingOff(request.Model));
            json.WriteEndObject();
            if (request.Thinking == LlmThinking.AdaptiveLow)
            {
                json.WriteStartObject("output_config"u8);
                json.WriteString("effort"u8, "low");
                json.WriteEndObject();
            }

            json.WriteBoolean("stream"u8, true);

            // One cache breakpoint, after the system prompt: a request renders the tools, then the system prompt, then
            // the messages, and the first two are fixed, so both are cached across an exchange's rounds and across
            // exchanges. Today's date is in the first message, after the breakpoint, so that it doesn't break the cache.
            json.WriteStartArray("system"u8);
            json.WriteStartObject();
            json.WriteString("type"u8, "text");
            json.WriteString("text"u8, request.System);
            json.WriteStartObject("cache_control"u8);
            json.WriteString("type"u8, "ephemeral");
            json.WriteEndObject();
            json.WriteEndObject();
            json.WriteEndArray();
            if (request.Tools.Count > 0)
            {
                json.WriteStartArray("tools"u8);
                foreach (var tool in request.Tools)
                {
                    json.WriteStartObject();
                    json.WriteString("name"u8, tool.Name);
                    json.WriteString("description"u8, tool.Description);
                    json.WritePropertyName("input_schema"u8);
                    json.WriteRawValue(tool.InputSchema);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteStartObject("tool_choice"u8);
                json.WriteString("type"u8, request.ToolChoiceNone ? "none" : "auto");
                json.WriteEndObject();
            }

            json.WritePropertyName("messages"u8);
            WriteMessages(json, request.Messages);
            json.WriteEndObject();
        }

        return buffer.WrittenMemory;
    }

    /// <summary>
    /// The messages as an array, each block as the request writes it, so that the transcript holds them as they were
    /// sent (docs/app-files.md "The Transcript").
    /// </summary>
    internal static void WriteMessages(Utf8JsonWriter json, IEnumerable<LlmMessage> messages)
    {
        json.WriteStartArray();
        foreach (var message in messages)
        {
            json.WriteStartObject();
            json.WriteString("role"u8, message.Role);
            json.WriteStartArray("content"u8);
            foreach (var block in message.Content)
            {
                WriteBlock(json, block);
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        json.WriteEndArray();
    }

    private static void WriteBlock(Utf8JsonWriter json, LlmBlock block)
    {
        json.WriteStartObject();
        Action write = block switch
        {
            TextBlock text => () =>
            {
                json.WriteString("type"u8, "text");
                json.WriteString("text"u8, text.Text);
            },
            ToolUseBlock use => () =>
            {
                json.WriteString("type"u8, "tool_use");
                json.WriteString("id"u8, use.Id);
                json.WriteString("name"u8, use.Name);
                json.WritePropertyName("input"u8);
                use.Input.WriteTo(json);
            },
            ThinkingBlock thinking => () =>
            {
                json.WriteString("type"u8, "thinking");
                json.WriteString("thinking"u8, thinking.Thinking);
                json.WriteString("signature"u8, thinking.Signature);
            },
            RedactedThinkingBlock redacted => () =>
            {
                json.WriteString("type"u8, "redacted_thinking");
                json.WriteString("data"u8, redacted.Data);
            },
            ToolResultBlock result => () =>
            {
                json.WriteString("type"u8, "tool_result");
                json.WriteString("tool_use_id"u8, result.ToolUseId);
                json.WriteString("content"u8, result.Content.Span);
                if (result.IsError)
                {
                    json.WriteBoolean("is_error"u8, true);
                }
            },
        };
        write();
        json.WriteEndObject();
    }

    /// <summary>
    /// Reads the stream's events into the response: text blocks as their deltas arrive, handed to
    /// <paramref name="text"/>, and tool uses with their input's JSON gathered whole. An <c>error</c> event fails it.
    /// </summary>
    internal static async Task<LlmResponse> ReadEventsAsync(Stream stream, Action<string>? text, CancellationToken cancellation)
    {
        // The lines are read as UTF-8 into one pooled buffer, and each event is parsed from its bytes in a synchronous
        // helper, since a reader over a span can't cross an await; only a text delta becomes a string.
        using var lines = new Utf8Lines(new BoundedStream(stream, LargestResponse));
        var events = new EventReader(text);
        while (!events.Ended && await lines.NextAsync(cancellation).ConfigureAwait(false))
        {
            events.Take(lines.Current.Span);
        }

        if (!events.Ended)
        {
            throw new InvalidOperationException("The stream ended early");
        }

        return events.Response();
    }

    /// <summary>
    /// The stream's events as they are read, each from the bytes of its <c>data:</c> line. A field that is missing
    /// throws <see cref="KeyNotFoundException"/>, and one of the wrong kind <see cref="InvalidOperationException"/>, as
    /// <see cref="JsonElement"/>'s would, so that the request fails alike.
    /// </summary>
    private sealed class EventReader(Action<string>? text)
    {
        private readonly SortedDictionary<int, BlockBuilder> _blocks = [];
        private string? _stopReason;
        private int _input;
        private int _cacheRead;
        private int _cacheWrite;
        private int _output;

        /// <summary>Whether <c>message_stop</c> has been read.</summary>
        public bool Ended { get; private set; }

        public LlmResponse Response() =>
            new([.. _blocks.Values.Where(b => b.Kind != BlockKind.Ignored).Select(b => b.Build())], _stopReason, _input, _output, _cacheRead, _cacheWrite);

        /// <summary>Takes one line of the stream; a line that is not an event's data is passed over.</summary>
        public void Take(ReadOnlySpan<byte> line)
        {
            if (!line.StartsWith("data:"u8))
            {
                return;
            }

            var json = line[5..];
            var root = Fields.Of(json);
            switch (root.Type(json))
            {
                case EventType.MessageStart:
                    var message = json[Required(root.Message)];
                    _input = TokenCount(message, "input_tokens"u8);
                    _cacheRead = TokenCount(message, "cache_read_input_tokens"u8);
                    _cacheWrite = TokenCount(message, "cache_creation_input_tokens"u8);
                    break;
                case EventType.ContentBlockStart:
                    var block = json[Required(root.ContentBlock)];
                    var index = NumberOf(json[Required(root.Index)]);
                    var type = block[Required(Find(block, "type"u8))];
                    _blocks[index] = IsString(type, "tool_use"u8)
                        ? new BlockBuilder(TextOf(block[Required(Find(block, "id"u8))]), TextOf(block[Required(Find(block, "name"u8))]))
                        : IsString(type, "text"u8) ? new BlockBuilder(null, null)
                        : IsString(type, "thinking"u8) ? new BlockBuilder(null, null) { Kind = BlockKind.Thinking }
                        : IsString(type, "redacted_thinking"u8) ? new BlockBuilder(null, null) { Kind = BlockKind.RedactedThinking, Data = TextOf(block[Required(Find(block, "data"u8))]) }
                        : new BlockBuilder(null, null) { Kind = BlockKind.Ignored };
                    break;
                case EventType.ContentBlockDelta:
                    var delta = json[Required(root.Delta)];
                    var builder = _blocks[NumberOf(json[Required(root.Index)])];
                    var kind = delta[Required(Find(delta, "type"u8))];
                    if (IsString(kind, "text_delta"u8))
                    {
                        var piece = TextOf(delta[Required(Find(delta, "text"u8))]) ?? string.Empty;
                        builder.Text.Append(piece);
                        text?.Invoke(piece);
                    }
                    else if (IsString(kind, "input_json_delta"u8))
                    {
                        Append(builder.Text, delta[Required(Find(delta, "partial_json"u8))]);
                    }
                    else if (IsString(kind, "thinking_delta"u8))
                    {
                        Append(builder.Text, delta[Required(Find(delta, "thinking"u8))]);
                    }
                    else if (IsString(kind, "signature_delta"u8))
                    {
                        Append(builder.Signature, delta[Required(Find(delta, "signature"u8))]);
                    }

                    break;
                case EventType.MessageDelta:
                    var change = json[Required(root.Delta)];
                    if (Find(change, "stop_reason"u8) is { } stop && Kind(change[stop]) == JsonTokenType.String)
                    {
                        _stopReason = TextOf(change[stop]);
                    }

                    _output = TokenCount(json, "output_tokens"u8);
                    break;
                case EventType.MessageStop:
                    Ended = true;
                    break;
                case EventType.Error:
                    throw new InvalidOperationException("The stream ended in an error");
                case EventType.Other:
                    break;
            }
        }

        private static Range Required(Range? field) => field ?? throw new KeyNotFoundException("A field the event needs is missing");

        /// <summary>The count <c>usage</c> holds under <paramref name="name"/> in the object <paramref name="holder"/>; 0 when it has none.</summary>
        private static int TokenCount(ReadOnlySpan<byte> holder, ReadOnlySpan<byte> name)
        {
            if (Find(holder, "usage"u8) is not { } usage || Find(holder[usage], name) is not { } count)
            {
                return 0;
            }

            var reader = Reader(holder[usage][count]);
            return reader.TryGetInt32(out var value) ? value : 0;
        }
    }

    /// <summary>The kinds of event the client reads.</summary>
    private enum EventType
    {
        Other,
        MessageStart,
        ContentBlockStart,
        ContentBlockDelta,
        MessageDelta,
        MessageStop,
        Error,
    }

    /// <summary>Where an event's fields are in its JSON, found in one pass that decodes none of them.</summary>
    private readonly record struct Fields(Range? TypeField, Range? Index, Range? Message, Range? ContentBlock, Range? Delta)
    {
        public static Fields Of(ReadOnlySpan<byte> json)
        {
            Range? type = null, index = null, message = null, block = null, delta = null;
            var reader = new Utf8JsonReader(json);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                throw new InvalidOperationException("An event is not an object");
            }

            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                // A field given twice counts as its last, as a JSON element reads it.
                ref var field = ref type;
                if (reader.ValueTextEquals("type"u8))
                {
                    field = ref type;
                }
                else if (reader.ValueTextEquals("index"u8))
                {
                    field = ref index;
                }
                else if (reader.ValueTextEquals("message"u8))
                {
                    field = ref message;
                }
                else if (reader.ValueTextEquals("content_block"u8))
                {
                    field = ref block;
                }
                else if (reader.ValueTextEquals("delta"u8))
                {
                    field = ref delta;
                }
                else
                {
                    reader.Read();
                    reader.Skip();
                    continue;
                }

                field = ValueRange(ref reader);
            }

            // The rest is read too, so that text after the event fails it, as a whole parse of it did.
            while (reader.Read())
            {
            }

            return new Fields(type, index, message, block, delta);
        }

        /// <summary>The event's kind; a missing <c>type</c> throws, as a JSON element's missing field does.</summary>
        public EventType Type(ReadOnlySpan<byte> json)
        {
            var type = json[TypeField ?? throw new KeyNotFoundException("An event has no type")];
            return Kind(type) == JsonTokenType.Null ? EventType.Other
                : IsString(type, "message_start"u8) ? EventType.MessageStart
                : IsString(type, "content_block_start"u8) ? EventType.ContentBlockStart
                : IsString(type, "content_block_delta"u8) ? EventType.ContentBlockDelta
                : IsString(type, "message_delta"u8) ? EventType.MessageDelta
                : IsString(type, "message_stop"u8) ? EventType.MessageStop
                : IsString(type, "error"u8) ? EventType.Error
                : EventType.Other;
        }
    }

    /// <summary>Where the value after the property name the reader is on lies, the reader left at its end.</summary>
    private static Range ValueRange(ref Utf8JsonReader reader)
    {
        reader.Read();
        var start = (int)reader.TokenStartIndex;
        reader.Skip();
        return start..(int)reader.BytesConsumed;
    }

    /// <summary>Where the field <paramref name="name"/> of the object <paramref name="json"/> lies in it; null when it has none.</summary>
    private static Range? Find(ReadOnlySpan<byte> json, ReadOnlySpan<byte> name)
    {
        var reader = Reader(json);
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new InvalidOperationException("A field is looked for in a value that is not an object");
        }

        Range? found = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var match = reader.ValueTextEquals(name);
            var value = ValueRange(ref reader);
            if (match)
            {
                found = value;
            }
        }

        return found;
    }

    /// <summary>A reader on the first token of <paramref name="value"/>.</summary>
    private static Utf8JsonReader Reader(ReadOnlySpan<byte> value)
    {
        var reader = new Utf8JsonReader(value);
        reader.Read();
        return reader;
    }

    private static JsonTokenType Kind(ReadOnlySpan<byte> value) => Reader(value).TokenType;

    /// <summary>Whether <paramref name="value"/> is the string <paramref name="expected"/>; a value that is no string nor null throws.</summary>
    private static bool IsString(ReadOnlySpan<byte> value, ReadOnlySpan<byte> expected)
    {
        var reader = Reader(value);
        return reader.TokenType switch
        {
            JsonTokenType.String => reader.ValueTextEquals(expected),
            JsonTokenType.Null => false,
            _ => throw new InvalidOperationException("A value that should be text is not"),
        };
    }

    private static string? TextOf(ReadOnlySpan<byte> value) => Reader(value).GetString();

    private static int NumberOf(ReadOnlySpan<byte> value) => Reader(value).GetInt32();

    /// <summary>Appends a string value, unescaped through a rented buffer, so that no string of it is made; null appends nothing.</summary>
    private static void Append(StringBuilder into, ReadOnlySpan<byte> value)
    {
        var reader = Reader(value);
        if (reader.TokenType == JsonTokenType.Null)
        {
            return;
        }

        if (reader.TokenType != JsonTokenType.String)
        {
            throw new InvalidOperationException("A value that should be text is not");
        }

        var chars = ArrayPool<char>.Shared.Rent(Math.Max(reader.ValueSpan.Length, 1));
        try
        {
            into.Append(chars, 0, reader.CopyString(chars));
        }
        finally
        {
            ArrayPool<char>.Shared.Return(chars, clearArray: true);
        }
    }

    /// <summary>
    /// The lines of a stream read as UTF-8 into one pooled buffer, which grows for a long line, ending at <c>\n</c>,
    /// <c>\r</c> or <c>\r\n</c> as a text reader's do. A line is valid until the next is read. The buffer is cleared as
    /// it goes back, since it held the answer (DATA-19).
    /// </summary>
    private sealed class Utf8Lines(Stream stream) : IDisposable
    {
        private byte[] _buffer = ArrayPool<byte>.Shared.Rent(4096);
        private int _start;
        private int _end;
        private bool _done;

        public ReadOnlyMemory<byte> Current { get; private set; }

        /// <summary>Reads the next line into <see cref="Current"/>; false at the stream's end.</summary>
        public async ValueTask<bool> NextAsync(CancellationToken cancellation)
        {
            while (!TryTake())
            {
                if (_done)
                {
                    if (_end == _start)
                    {
                        return false;
                    }

                    // The last line, with no line end.
                    Current = _buffer.AsMemory(_start, _end - _start);
                    _start = _end;
                    return true;
                }

                MakeRoom();
                var read = await stream.ReadAsync(_buffer.AsMemory(_end), cancellation).ConfigureAwait(false);
                _done = read == 0;
                _end += read;
            }

            return true;
        }

        public void Dispose()
        {
            ArrayPool<byte>.Shared.Return(_buffer, clearArray: true);
            _buffer = [];
        }

        private bool TryTake()
        {
            var data = _buffer.AsSpan(_start, _end - _start);
            var at = data.IndexOfAny((byte)'\r', (byte)'\n');
            if (at < 0)
            {
                return false;
            }

            var skip = 1;
            if (data[at] == '\r')
            {
                if (at + 1 == data.Length && !_done)
                {
                    // A \n may follow in the next read.
                    return false;
                }

                skip = at + 1 < data.Length && data[at + 1] == '\n' ? 2 : 1;
            }

            Current = _buffer.AsMemory(_start, at);
            _start += at + skip;
            return true;
        }

        /// <summary>Moves what is left to the buffer's start, and grows the buffer when that leaves no room.</summary>
        private void MakeRoom()
        {
            var left = _end - _start;
            if (_start > 0)
            {
                _buffer.AsSpan(_start, left).CopyTo(_buffer);
                _start = 0;
                _end = left;
            }

            if (_end == _buffer.Length)
            {
                var larger = ArrayPool<byte>.Shared.Rent(_buffer.Length * 2);
                _buffer.AsSpan(0, _end).CopyTo(larger);
                ArrayPool<byte>.Shared.Return(_buffer, clearArray: true);
                _buffer = larger;
            }
        }
    }

    private enum BlockKind
    {
        TextOrToolUse,
        Thinking,
        RedactedThinking,
        Ignored,
    }

    /// <summary>A block as its events build it.</summary>
    private sealed class BlockBuilder(string? id, string? name)
    {
        public StringBuilder Text { get; } = new();

        public StringBuilder Signature { get; } = new();

        public BlockKind Kind { get; init; }

        public string? Data { get; init; }

        public LlmBlock Build()
        {
            if (Kind == BlockKind.Thinking)
            {
                return new ThinkingBlock(Text.ToString(), Signature.ToString());
            }

            if (Kind == BlockKind.RedactedThinking)
            {
                return new RedactedThinkingBlock(Data ?? string.Empty);
            }

            if (id is null || name is null)
            {
                return new TextBlock(Text.ToString());
            }

            using var input = JsonDocument.Parse(Text.Length == 0 ? "{}" : Text.ToString());
            return new ToolUseBlock(id, name, input.RootElement.Clone());
        }
    }

    /// <summary>A stream that fails once more than its bound has been read from it (CLOUD-9).</summary>
    private sealed class BoundedStream(Stream inner, long bound) : Stream
    {
        private long _read;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => _read;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Count(await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false));

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private int Count(int read)
        {
            _read += read;
            return _read > bound ? throw new LlmException(LlmFailure.TooLarge) : read;
        }
    }
}
