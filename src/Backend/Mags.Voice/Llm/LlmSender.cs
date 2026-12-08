using System.Diagnostics;
using System.Globalization;
using Mags.Keys;
using Mags.Logging;

namespace Mags.Voice.Llm;

/// <summary>
/// Sends one request to the LLM for an exchange or a debrief alike, so that each is bounded, logged and judged the same
/// way: it reads the key for the request alone (DATA-15), bounds it by 15 seconds (CLOUD-4), logs its model, its time
/// and its token counts or the kind of failure (docs/voice.md "The App's Log"), and keeps whether the API refused the
/// key, until a request is accepted (docs/voice-llm-allow-list.md "The Keys").
/// </summary>
public sealed class LlmSender(ILlmClient client, IKeyStore keys, TimeProvider time, AppLog log)
{
    /// <summary>The bound on one request (CLOUD-4).</summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

    /// <summary>Raised when <see cref="KeyRefused"/> changes.</summary>
    public event Action? KeyRefusedChanged;

    /// <summary>
    /// Whether the API refused the key at the last request it answered, so that the tray says so until one is
    /// accepted; read on any thread, and set only by a request's answer, which raises <see cref="KeyRefusedChanged"/>
    /// when it changes.
    /// </summary>
    public bool KeyRefused
    {
        get => Volatile.Read(ref field);
        private set
        {
            if (Volatile.Read(ref field) == value)
            {
                return;
            }

            Volatile.Write(ref field, value);
            KeyRefusedChanged?.Invoke();
        }
    }

    // Raised by each change of the key, so that a refusal of a request sent with the key before is not taken for one of
    // the new key's.
    private int _keyGeneration;

    /// <summary>
    /// The player kept another key or removed it, so that a refusal of the one before no longer says anything: the
    /// answer of the next request sent with the new key says whether it is refused.
    /// </summary>
    public void KeyChanged()
    {
        Interlocked.Increment(ref _keyGeneration);
        KeyRefused = false;
    }

    /// <summary>Whether the key is set, checked without reading it. A store Windows refuses counts as no key, and is logged by its error code alone.</summary>
    public bool HasKey()
    {
        try
        {
            return keys.Has(ApiKeys.Anthropic);
        }
        catch (KeyStoreException e)
        {
            log.Warning($"The keys can't be read: {e.Message}");
            return false;
        }
    }

    /// <summary>
    /// Sends <paramref name="request"/> once, handing each piece of text to <paramref name="text"/> as it streams in.
    /// </summary>
    /// <exception cref="LlmException">The key can't be read, or the request failed.</exception>
    /// <exception cref="OperationCanceledException">The request's 15 seconds passed, or the token was cancelled.</exception>
    public async Task<LlmResponse> SendAsync(LlmRequest request, Action<string>? text, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var timeout = new CancellationTokenSource(RequestTimeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellation);
        var started = Stopwatch.GetTimestamp();
        var generation = Volatile.Read(ref _keyGeneration);
        var key = ReadKey() ?? throw new LlmException(LlmFailure.KeyRefused);
        try
        {
            var response = await client.SendAsync(request, key, text, linked.Token).ConfigureAwait(false);
            log.Info(string.Create(CultureInfo.InvariantCulture, $"A request to {request.Model} took {(long)Stopwatch.GetElapsedTime(started).TotalMilliseconds} ms, {response.InputTokens} tokens in, {response.CacheReadTokens} read from the cache and {response.CacheWriteTokens} written to it, {response.OutputTokens} out, and stopped at {response.StopReason}"));
            KeyRefused = false;
            return response;
        }
        catch (LlmException e)
        {
            log.Info(string.Create(CultureInfo.InvariantCulture, $"A request to {request.Model} failed after {(long)Stopwatch.GetElapsedTime(started).TotalMilliseconds} ms: {e.Message}"));
            if (e.Failure == LlmFailure.KeyRefused && generation == Volatile.Read(ref _keyGeneration))
            {
                KeyRefused = true;
            }

            throw;
        }
    }

    /// <summary>The key, read for one request and held only while it is built and sent (DATA-15).</summary>
    private string? ReadKey()
    {
        try
        {
            return keys.Read(ApiKeys.Anthropic);
        }
        catch (KeyStoreException e)
        {
            log.Warning($"The keys can't be read: {e.Message}");
            return null;
        }
    }
}
