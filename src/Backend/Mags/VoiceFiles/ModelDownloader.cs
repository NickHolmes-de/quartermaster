using System.Buffers;
using System.Security.Cryptography;
using Mags.Voice.Recognition;

namespace Mags.VoiceFiles;

/// <summary>How a download ended.</summary>
internal enum DownloadOutcome
{
    /// <summary>It matched its pin and is in its temporary file, for the caller to move into place.</summary>
    Checked,

    /// <summary>It was not the file pinned, and was deleted.</summary>
    FailedPin,

    /// <summary>It was larger than its pinned size, and was deleted.</summary>
    TooLarge,

    /// <summary>The host or the network failed, and nothing was kept.</summary>
    Failed,
}

/// <summary>A download's outcome, the temporary file it is in when checked, and why it failed when it did.</summary>
internal sealed record Download(DownloadOutcome Outcome, string? Path, string? Why = null);

/// <summary>
/// Fetches a pinned file on the player's consent (docs/voice.md "Setting Voice Up", CLOUD-12): over HTTPS from the address the code names,
/// with Windows' certificate checks on and redirects followed, since the pin and not the host vouches for the file and
/// no key or data of the player's goes with the request. The file is written to a temporary file in the folder given,
/// never more than its pinned size, hashed as it is written, and kept only when it matches its pin. The network is
/// behind the <see cref="HttpMessageHandler"/>, so that the tests stand in for it.
/// </summary>
internal sealed class ModelDownloader(HttpMessageHandler handler) : IDisposable
{
    /// <summary>The extension of a download not yet checked, so that setup can clear one a crash left behind.</summary>
    public const string PartExtension = ".download";

    private readonly HttpClient _http = new(handler) { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>The handler of the real downloads: redirects followed, at most a few, and no cookies.</summary>
    public static SocketsHttpHandler Handler() => new()
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 5,
        UseCookies = false,
        UseProxy = true,
    };

    public void Dispose() => _http.Dispose();

    /// <summary>
    /// Downloads <paramref name="download"/> into a temporary file in <paramref name="folder"/>, reporting the bytes
    /// written so far. A file that fails its pin or its size bound, or any failure, leaves nothing behind.
    /// </summary>
    public async Task<Download> FetchAsync(PinnedDownload download, string folder, Action<long> progress, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(download);
        ArgumentNullException.ThrowIfNull(progress);
        if (download.Address.Scheme != Uri.UriSchemeHttps)
        {
            return new(DownloadOutcome.Failed, null, "its address is not HTTPS");
        }

        var part = Path.Combine(folder, download.File.Name + "." + Path.GetRandomFileName() + PartExtension);
        var kept = false;
        try
        {
            using var response = await _http.GetAsync(download.Address, HttpCompletionOption.ResponseHeadersRead, cancellation);
            if (response.RequestMessage?.RequestUri is { } final && final.Scheme != Uri.UriSchemeHttps)
            {
                return new(DownloadOutcome.Failed, null, "it was redirected away from HTTPS");
            }

            if (!response.IsSuccessStatusCode)
            {
                return new(DownloadOutcome.Failed, null, $"the host answered {(int)response.StatusCode}");
            }

            if (response.Content.Headers.ContentLength > download.Size)
            {
                return new(DownloadOutcome.TooLarge, null);
            }

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var body = await response.Content.ReadAsStreamAsync(cancellation))
            await using (var file = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous))
            {
                // Pooled, since a download is the model's file, and nothing of the player's passes through it.
                var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
                try
                {
                    long written = 0;
                    int read;
                    while ((read = await body.ReadAsync(buffer.AsMemory(0, BufferSize), cancellation)) > 0)
                    {
                        written += read;
                        if (written > download.Size)
                        {
                            return new(DownloadOutcome.TooLarge, null);
                        }

                        hash.AppendData(buffer, 0, read);
                        await file.WriteAsync(buffer.AsMemory(0, read), cancellation);
                        progress(written);
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                }

                file.Flush(flushToDisk: true);
            }

            if (!MatchesPin(hash, download.File.Sha256))
            {
                return new(DownloadOutcome.FailedPin, null);
            }

            kept = true;
            return new(DownloadOutcome.Checked, part);
        }
        catch (HttpRequestException e)
        {
            return new(DownloadOutcome.Failed, null, e.HttpRequestError == HttpRequestError.Unknown ? "the download failed" : $"the download failed: {e.HttpRequestError}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new(DownloadOutcome.Failed, null, $"it can't be written: {e.GetType().Name}");
        }
        finally
        {
            if (!kept)
            {
                Delete(part);
            }
        }
    }

    private const int BufferSize = 81920;

    /// <summary>Whether the hash is the pin's SHA-256, in lower-case hex, compared on the stack with no string made.</summary>
    private static bool MatchesPin(IncrementalHash hash, string sha256)
    {
        Span<byte> digest = stackalloc byte[32];
        hash.GetHashAndReset(digest);
        Span<char> hex = stackalloc char[64];
        Convert.TryToHexStringLower(digest, hex, out _);
        return hex.SequenceEqual(sha256);
    }

    /// <summary>Deletes a file if it is there; one that can't be deleted is left, and cleared at the next setup.</summary>
    public static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Left for the next run of setup, which clears every unfinished download.
        }
    }
}
