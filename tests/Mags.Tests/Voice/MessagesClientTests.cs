using System.Text;
using System.Text.Json;
using Mags.Voice.Llm;

namespace Mags.Tests.Voice;

public sealed class MessagesClientTests
{
    [Fact]
    public void Write_SendsTheRequestAsTheApiTakesIt()
    {
        var request = new LlmRequest(
            LlmModels.Exchange,
            1024,
            "system",
            LlmTools.All,
            [
                new("user", [new TextBlock("what did I make")]),
                new("assistant", [new ToolUseBlock("toolu_1", "where_am_i", JsonElement.Parse("{}"))]),
                new("user", [new ToolResultBlock("toolu_1", """{"error":"x"}"""u8.ToArray(), true)]),
            ],
            ToolChoiceNone: true);

        using var json = JsonDocument.Parse(MessagesClient.Write(request));
        var root = json.RootElement;

        Assert.Equal("claude-haiku-5-5", root.GetProperty("model").GetString());
        Assert.Equal(1024, root.GetProperty("max_tokens").GetInt32());
        Assert.False(root.TryGetProperty("temperature", out _));
        Assert.Equal("disabled", root.GetProperty("thinking").GetProperty("type").GetString());
        Assert.True(root.GetProperty("stream").GetBoolean());
        Assert.Equal("none", root.GetProperty("tool_choice").GetProperty("type").GetString());
        Assert.Equal(LlmTools.All.Count, root.GetProperty("tools").GetArrayLength());
        var result = root.GetProperty("messages")[2].GetProperty("content")[0];
        Assert.Equal(("tool_result", "toolu_1", true), (result.GetProperty("type").GetString(), result.GetProperty("tool_use_id").GetString(), result.GetProperty("is_error").GetBoolean()));
    }

    [Fact]
    public void Write_PutsTheOneCacheBreakpointAfterTheSystemPrompt_AfterTheTools()
    {
        var request = new LlmRequest(LlmModels.Exchange, 1024, Answers.SystemPrompt, LlmTools.All, [new("user", [new TextBlock("Today is 2026-12-01.")])], ToolChoiceNone: false);

        var written = Encoding.UTF8.GetString(MessagesClient.Write(request).Span);
        using var json = JsonDocument.Parse(written);
        var system = Assert.Single(json.RootElement.GetProperty("system").EnumerateArray());

        Assert.Equal(("text", Answers.SystemPrompt), (system.GetProperty("type").GetString(), system.GetProperty("text").GetString()));
        Assert.Equal("ephemeral", system.GetProperty("cache_control").GetProperty("type").GetString());
        Assert.Equal(1, written.Split("cache_control").Length - 1);
        Assert.DoesNotContain(json.RootElement.GetProperty("tools").EnumerateArray(), t => t.TryGetProperty("cache_control", out _));
        Assert.DoesNotContain("2026-12-01", system.GetProperty("text").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(LlmModels.Haiku, LlmThinking.Off, "disabled", null)]
    [InlineData(LlmModels.Haiku, LlmThinking.AdaptiveLow, "adaptive", "low")]
    [InlineData(LlmModels.Sonnet, LlmThinking.Off, "between_tools", null)]
    public void Write_SendsTheThinkingAsked(string model, LlmThinking thinking, string type, string? effort)
    {
        var request = new LlmRequest(model, 1024, "system", LlmTools.All, [new("user", [new TextBlock("will I make it")])], ToolChoiceNone: false, thinking);

        using var json = JsonDocument.Parse(MessagesClient.Write(request));
        var root = json.RootElement;

        Assert.Equal(type, root.GetProperty("thinking").GetProperty("type").GetString());
        Assert.Equal(effort, root.TryGetProperty("output_config", out var config) ? config.GetProperty("effort").GetString() : null);
    }

    [Fact]
    public async Task ThinkingBlocks_AreReadAndSentBackUnchanged()
    {
        var events = string.Join("\n",
            Event("""{"type":"message_start","message":{"usage":{"input_tokens":40}}}"""),
            Event("""{"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":"","signature":""}}"""),
            Event("""{"type":"content_block_delta","index":0,"delta":{"type":"signature_delta","signature":"c2lnbmF0dXJl"}}"""),
            Event("""{"type":"content_block_start","index":1,"content_block":{"type":"redacted_thinking","data":"ZW5jcnlwdGVk"}}"""),
            Event("""{"type":"content_block_start","index":2,"content_block":{"type":"tool_use","id":"toolu_1","name":"where_am_i","input":{}}}"""),
            Event("""{"type":"message_delta","delta":{"stop_reason":"tool_use"},"usage":{"output_tokens":20}}"""),
            Event("""{"type":"message_stop"}"""));
        var streamed = new StringBuilder();

        var response = await MessagesClient.ReadEventsAsync(new MemoryStream(Encoding.UTF8.GetBytes(events)), piece => streamed.Append(piece), TestContext.Current.CancellationToken);
        var request = new LlmRequest(LlmModels.Exchange, 1024, "system", LlmTools.All, [new("user", [new TextBlock("will I make it")]), new("assistant", response.Content)], ToolChoiceNone: false, LlmThinking.AdaptiveLow);
        using var json = JsonDocument.Parse(MessagesClient.Write(request));
        var sent = json.RootElement.GetProperty("messages")[1].GetProperty("content");

        Assert.Empty(streamed.ToString());
        Assert.Equal(new ThinkingBlock("", "c2lnbmF0dXJl"), response.Content[0]);
        Assert.Equal(new RedactedThinkingBlock("ZW5jcnlwdGVk"), response.Content[1]);
        Assert.Equal(("thinking", "", "c2lnbmF0dXJl"), (sent[0].GetProperty("type").GetString(), sent[0].GetProperty("thinking").GetString(), sent[0].GetProperty("signature").GetString()));
        Assert.Equal(("redacted_thinking", "ZW5jcnlwdGVk"), (sent[1].GetProperty("type").GetString(), sent[1].GetProperty("data").GetString()));
        Assert.Equal("tool_use", sent[2].GetProperty("type").GetString());
    }

    [Fact]
    public async Task ReadEvents_GivesTheCacheCounts()
    {
        var events = string.Join("\n",
            Event("""{"type":"message_start","message":{"usage":{"input_tokens":40,"cache_read_input_tokens":3100,"cache_creation_input_tokens":0}}}"""),
            Event("""{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}"""),
            Event("""{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Yes."}}"""),
            Event("""{"type":"message_delta","delta":{"stop_reason":"end_turn"},"usage":{"output_tokens":3}}"""),
            Event("""{"type":"message_stop"}"""));

        var response = await MessagesClient.ReadEventsAsync(new MemoryStream(Encoding.UTF8.GetBytes(events)), null, TestContext.Current.CancellationToken);

        Assert.Equal((40, 3100, 0, 3), (response.InputTokens, response.CacheReadTokens, response.CacheWriteTokens, response.OutputTokens));
    }

    [Fact]
    public async Task ReadEvents_BuildsTextAndToolUses_AndStreamsTheText()
    {
        var events = string.Join("\n",
            Event("""{"type":"message_start","message":{"usage":{"input_tokens":120}}}"""),
            Event("""{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}"""),
            Event("""{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Mining made "}}"""),
            Event("""{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"41,000."}}"""),
            Event("""{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"toolu_9","name":"where_am_i","input":{}}}"""),
            Event("""{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{\"period\": \"all\","}}"""),
            Event("""{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":" \"by\": \"ship\"}"}}"""),
            Event("""{"type":"message_delta","delta":{"stop_reason":"tool_use"},"usage":{"output_tokens":30}}"""),
            Event("""{"type":"message_stop"}"""));
        var streamed = new StringBuilder();

        var response = await MessagesClient.ReadEventsAsync(new MemoryStream(Encoding.UTF8.GetBytes(events)), piece => streamed.Append(piece), TestContext.Current.CancellationToken);

        Assert.Equal("Mining made 41,000.", streamed.ToString());
        Assert.Equal(("tool_use", 120, 30), (response.StopReason, response.InputTokens, response.OutputTokens));
        var use = Assert.IsType<ToolUseBlock>(response.Content[1].Value);
        Assert.Equal("ship", use.Input.GetProperty("by").GetString());
    }

    [Fact]
    public async Task ReadEvents_AResponseLargerThanTheBound_IsRefused()
    {
        var huge = Event($$"""{"type":"ping","padding":"{{new string('x', MessagesClient.LargestResponse)}}"}""");

        var e = await Assert.ThrowsAsync<LlmException>(() => MessagesClient.ReadEventsAsync(new MemoryStream(Encoding.UTF8.GetBytes(huge)), null, TestContext.Current.CancellationToken));

        Assert.Equal(LlmFailure.TooLarge, e.Failure);
    }

    [Theory]
    [InlineData(401, LlmFailure.KeyRefused)]
    [InlineData(403, LlmFailure.KeyRefused)]
    [InlineData(429, LlmFailure.Failed)]
    [InlineData(529, LlmFailure.Failed)]
    public async Task Send_AStatusThatFails_EndsTheExchange(int status, LlmFailure failure)
    {
        var handler = new FakeHandler(status);
        using var client = new MessagesClient(handler);

        var e = await Assert.ThrowsAsync<LlmException>(() => client.SendAsync(Request(), "sk-ant-MARKERkey", null, TestContext.Current.CancellationToken));

        Assert.Equal(failure, e.Failure);
        Assert.Equal(1, handler.Calls);
        Assert.DoesNotContain("MARKER", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Send_GoesToTheNamedHostWithTheKeyAndVersion()
    {
        var handler = new FakeHandler(200, Event("""{"type":"message_stop"}"""));
        using var client = new MessagesClient(handler);

        await client.SendAsync(Request(), "sk-ant-key", null, TestContext.Current.CancellationToken);

        Assert.Equal(MessagesClient.Endpoint, handler.Uri);
        Assert.Equal(("sk-ant-key", MessagesClient.ApiVersion), (handler.Key, handler.Version));
    }

    [Fact]
    public async Task Send_ARequestOverTheBound_IsNotSent()
    {
        var handler = new FakeHandler(200);
        using var client = new MessagesClient(handler);
        var request = Request() with { Messages = [new("user", [new TextBlock(new string('x', MessagesClient.LargestRequest))])] };

        var e = await Assert.ThrowsAsync<LlmException>(() => client.SendAsync(request, "k", null, TestContext.Current.CancellationToken));

        Assert.Equal(LlmFailure.TooLarge, e.Failure);
        Assert.Equal(0, handler.Calls);
    }

    private static LlmRequest Request() => new(LlmModels.Exchange, 1024, "system", LlmTools.All, [new("user", [new TextBlock("hello")])], false);

    private static string Event(string data) => $"event: x\ndata: {data}\n";

    private sealed class FakeHandler(int status, string body = "") : HttpMessageHandler
    {
        public int Calls { get; private set; }

        public Uri? Uri { get; private set; }

        public string? Key { get; private set; }

        public string? Version { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Uri = request.RequestUri;
            Key = request.Headers.GetValues("x-api-key").Single();
            Version = request.Headers.GetValues("anthropic-version").Single();
            return Task.FromResult(new HttpResponseMessage((System.Net.HttpStatusCode)status) { Content = new StringContent(body) });
        }
    }
}
