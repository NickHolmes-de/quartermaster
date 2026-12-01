using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Quartermaster.Voice.Llm;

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

        using var message = new HttpRequestMessage(HttpMethod.Post, Endpoint) { Content = new ByteArrayContent(body) };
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

    /// <summary>The request's JSON, written by hand so that only what is named here goes into it.</summary>
    internal static byte[] Write(LlmRequest request)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("model", request.Model);
            json.WriteNumber("max_tokens", request.MaxTokens);
            json.WriteStartObject("thinking");
            json.WriteString("type", request.Thinking == LlmThinking.AdaptiveLow ? "adaptive" : LlmModels.ThinkingOff(request.Model));
            json.WriteEndObject();
            if (request.Thinking == LlmThinking.AdaptiveLow)
            {
                json.WriteStartObject("output_config");
                json.WriteString("effort", "low");
                json.WriteEndObject();
            }

            json.WriteBoolean("stream", true);

            // One cache breakpoint, after the system prompt: a request renders the tools, then the system prompt, then
            // the messages, and the first two are fixed, so both are cached across an exchange's rounds and across
            // exchanges. Today's date is in the first message, after the breakpoint, so that it doesn't break the cache.
            json.WriteStartArray("system");
            json.WriteStartObject();
            json.WriteString("type", "text");
            json.WriteString("text", request.System);
            json.WriteStartObject("cache_control");
            json.WriteString("type", "ephemeral");
            json.WriteEndObject();
            json.WriteEndObject();
            json.WriteEndArray();
            if (request.Tools.Count > 0)
            {
                json.WriteStartArray("tools");
                foreach (var tool in request.Tools)
                {
                    json.WriteStartObject();
                    json.WriteString("name", tool.Name);
                    json.WriteString("description", tool.Description);
                    json.WritePropertyName("input_schema");
                    json.WriteRawValue(tool.InputSchema);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteStartObject("tool_choice");
                json.WriteString("type", request.ToolChoiceNone ? "none" : "auto");
                json.WriteEndObject();
            }

            json.WriteStartArray("messages");
            foreach (var message in request.Messages)
            {
                json.WriteStartObject();
                json.WriteString("role", message.Role);
                json.WriteStartArray("content");
                foreach (var block in message.Content)
                {
                    WriteBlock(json, block);
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    private static void WriteBlock(Utf8JsonWriter json, LlmBlock block)
    {
        json.WriteStartObject();
        Action write = block switch
        {
            TextBlock text => () =>
            {
                json.WriteString("type", "text");
                json.WriteString("text", text.Text);
            },
            ToolUseBlock use => () =>
            {
                json.WriteString("type", "tool_use");
                json.WriteString("id", use.Id);
                json.WriteString("name", use.Name);
                json.WritePropertyName("input");
                use.Input.WriteTo(json);
            },
            ThinkingBlock thinking => () =>
            {
                json.WriteString("type", "thinking");
                json.WriteString("thinking", thinking.Thinking);
                json.WriteString("signature", thinking.Signature);
            },
            RedactedThinkingBlock redacted => () =>
            {
                json.WriteString("type", "redacted_thinking");
                json.WriteString("data", redacted.Data);
            },
            ToolResultBlock result => () =>
            {
                json.WriteString("type", "tool_result");
                json.WriteString("tool_use_id", result.ToolUseId);
                json.WriteString("content", result.Content);
                if (result.IsError)
                {
                    json.WriteBoolean("is_error", true);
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
        using var reader = new StreamReader(new BoundedStream(stream, LargestResponse), Encoding.UTF8);
        var blocks = new SortedDictionary<int, BlockBuilder>();
        string? stopReason = null;
        var input = 0;
        var cacheRead = 0;
        var cacheWrite = 0;
        var output = 0;
        var ended = false;
        string? line;
        while (!ended && (line = await reader.ReadLineAsync(cancellation).ConfigureAwait(false)) is not null)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal))
            {
                continue;
            }

            using var data = JsonDocument.Parse(line.AsMemory(5));
            var root = data.RootElement;
            switch (root.GetProperty("type").GetString())
            {
                case "message_start":
                    var message = root.GetProperty("message");
                    input = TokenCount(message, "input_tokens");
                    cacheRead = TokenCount(message, "cache_read_input_tokens");
                    cacheWrite = TokenCount(message, "cache_creation_input_tokens");
                    break;
                case "content_block_start":
                    var block = root.GetProperty("content_block");
                    var index = root.GetProperty("index").GetInt32();
                    blocks[index] = block.GetProperty("type").GetString() switch
                    {
                        "tool_use" => new BlockBuilder(block.GetProperty("id").GetString(), block.GetProperty("name").GetString()),
                        "text" => new BlockBuilder(null, null),
                        "thinking" => new BlockBuilder(null, null) { Kind = BlockKind.Thinking },
                        "redacted_thinking" => new BlockBuilder(null, null) { Kind = BlockKind.RedactedThinking, Data = block.GetProperty("data").GetString() },
                        _ => new BlockBuilder(null, null) { Kind = BlockKind.Ignored },
                    };
                    break;
                case "content_block_delta":
                    var delta = root.GetProperty("delta");
                    var builder = blocks[root.GetProperty("index").GetInt32()];
                    switch (delta.GetProperty("type").GetString())
                    {
                        case "text_delta":
                            var piece = delta.GetProperty("text").GetString() ?? string.Empty;
                            builder.Text.Append(piece);
                            text?.Invoke(piece);
                            break;
                        case "input_json_delta":
                            builder.Text.Append(delta.GetProperty("partial_json").GetString());
                            break;
                        case "thinking_delta":
                            builder.Text.Append(delta.GetProperty("thinking").GetString());
                            break;
                        case "signature_delta":
                            builder.Signature.Append(delta.GetProperty("signature").GetString());
                            break;
                    }

                    break;
                case "message_delta":
                    if (root.GetProperty("delta").TryGetProperty("stop_reason", out var stop) && stop.ValueKind == JsonValueKind.String)
                    {
                        stopReason = stop.GetString();
                    }

                    output = TokenCount(root, "output_tokens");
                    break;
                case "message_stop":
                    ended = true;
                    break;
                case "error":
                    throw new InvalidOperationException("The stream ended in an error");
            }
        }

        if (!ended)
        {
            throw new InvalidOperationException("The stream ended early");
        }

        return new LlmResponse([.. blocks.Values.Where(b => b.Kind != BlockKind.Ignored).Select(b => b.Build())], stopReason, input, output, cacheRead, cacheWrite);
    }

    private static int TokenCount(JsonElement holder, string name) =>
        holder.TryGetProperty("usage", out var usage) && usage.TryGetProperty(name, out var count) && count.TryGetInt32(out var value) ? value : 0;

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
