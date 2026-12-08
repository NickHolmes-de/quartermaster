using Mags.Logging;
using Mags.Voice.Llm;

namespace Mags.Tests.Voice;

public sealed class LlmSenderTests : IDisposable
{
    private const string Key = "sk-ant-api03-MARKERkey000000000000";

    private readonly FakeLlmClient _llm = new();
    private readonly FakeKeyStore _keys = new() { Keys = { ["anthropic"] = Key } };
    private readonly TimerTime _time = new();
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly LlmSender _sender;
    private int _refusedChanged;

    public LlmSenderTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _sender = new LlmSender(_llm, _keys, _time, _log);
        _sender.KeyRefusedChanged += () => _refusedChanged++;
    }

    public void Dispose()
    {
        _log.Dispose();
        _logText.Dispose();
    }

    [Fact]
    public void HasKey_SaysWhetherTheKeyIsSet()
    {
        Assert.True(_sender.HasKey());

        _keys.Keys.Clear();
        Assert.False(_sender.HasKey());
    }

    [Fact]
    public void HasKey_AStoreWindowsRefuses_IsNoKey_LoggedByItsErrorCode()
    {
        _keys.Failure = 1312;

        Assert.False(_sender.HasKey());
        Assert.Contains("The keys can't be read", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Send_SendsTheKeyAndLogsTheRequestWithoutIt()
    {
        _llm.Answer("Done.");

        var response = await _sender.SendAsync(Request(), null, TestContext.Current.CancellationToken);

        Assert.Equal("end_turn", response.StopReason);
        Assert.Equal([Key], _llm.Keys);
        var log = _logText.ToString();
        Assert.Matches($@"A request to {LlmModels.Exchange} took \d+ ms, 100 tokens in, 0 read from the cache and 0 written to it, 20 out, and stopped at end_turn", log);
        Assert.DoesNotContain("MARKER", log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Send_NoKey_SendsNothing()
    {
        _keys.Keys.Clear();

        var failure = await Assert.ThrowsAsync<LlmException>(() => _sender.SendAsync(Request(), null, TestContext.Current.CancellationToken));

        Assert.Equal(LlmFailure.KeyRefused, failure.Failure);
        Assert.Empty(_llm.Requests);
    }

    [Fact]
    public async Task Send_AKeyRefused_IsKeptUntilARequestIsAccepted()
    {
        _llm.Fail(LlmFailure.KeyRefused, 401);
        _llm.Fail(LlmFailure.KeyRefused, 401);
        _llm.Answer("Done.");

        await Assert.ThrowsAsync<LlmException>(() => _sender.SendAsync(Request(), null, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<LlmException>(() => _sender.SendAsync(Request(), null, TestContext.Current.CancellationToken));
        Assert.True(_sender.KeyRefused);
        Assert.Equal(1, _refusedChanged);

        await _sender.SendAsync(Request(), null, TestContext.Current.CancellationToken);

        Assert.False(_sender.KeyRefused);
        Assert.Equal(2, _refusedChanged);
        Assert.Matches($@"A request to {LlmModels.Exchange} failed after \d+ ms: KeyRefused \(401\)", _logText.ToString());
    }

    [Fact]
    public async Task KeyChanged_AfterARefusal_ForgetsIt()
    {
        _llm.Fail(LlmFailure.KeyRefused, 401);
        await Assert.ThrowsAsync<LlmException>(() => _sender.SendAsync(Request(), null, TestContext.Current.CancellationToken));

        _sender.KeyChanged();

        Assert.False(_sender.KeyRefused);
        Assert.Equal(2, _refusedChanged);
    }

    [Fact]
    public async Task Send_RefusedAfterTheKeyChangedMeanwhile_IsNotTakenForTheNewKeys()
    {
        // The request was sent with the key before; the player keeps another while it is under way.
        _llm.Responses.Enqueue((_, _, _) =>
        {
            _sender.KeyChanged();
            throw new LlmException(LlmFailure.KeyRefused, 401);
        });

        await Assert.ThrowsAsync<LlmException>(() => _sender.SendAsync(Request(), null, TestContext.Current.CancellationToken));

        Assert.False(_sender.KeyRefused);
    }

    [Fact]
    public async Task Send_AnotherFailure_LeavesTheKeyAsItWas()
    {
        _llm.Fail(LlmFailure.Failed, 529);

        await Assert.ThrowsAsync<LlmException>(() => _sender.SendAsync(Request(), null, TestContext.Current.CancellationToken));

        Assert.False(_sender.KeyRefused);
        Assert.Equal(0, _refusedChanged);
    }

    [Fact]
    public async Task Send_ARequestThatHangs_EndsAfterFifteenSeconds()
    {
        _llm.Hang();

        var sending = _sender.SendAsync(Request(), null, TestContext.Current.CancellationToken);
        Assert.Equal(LlmSender.RequestTimeout, _time.LastDue);
        _time.FireAll();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sending);
    }

    private static LlmRequest Request() =>
        new(LlmModels.Exchange, 1024, "system", [], [new("user", [new TextBlock("hello")])], ToolChoiceNone: false);
}
