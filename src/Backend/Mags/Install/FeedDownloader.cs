using System.Buffers;
using System.Net;

namespace Mags.Install;

/// <summary>
/// Reads an update feed at an HTTPS address (INSTALL-7, INSTALL-8), in place of Velopack's downloader, which follows a
/// redirect to HTTP, reads a feed's file whole and writes a package however large, sends its own User-Agent, and tries
/// each address again in lower case. Every address, the first and each a redirect names, must be HTTPS before it is
/// requested, so that no request leaves over HTTP. Windows' certificate checks are left as they are. A request carries
/// no header of the app's own. A host that stalls, giving no headers or no bytes of the body for
/// <see cref="DefaultStall"/>, fails the request with a <see cref="TimeoutException"/>, so that a look always ends. The
/// network is behind the <see cref="HttpMessageHandler"/>, so that the tests stand in for it.
/// </summary>
/// <param name="stall">How long a request waits for the headers, or for each read of the body; <see cref="DefaultStall"/> when null.</param>
internal sealed class FeedDownloader(HttpMessageHandler handler, TimeSpan? stall = null) : IDisposable
{
    /// <summary>The most redirects one request follows.</summary>
    public const int MaxRedirects = 5;

    /// <summary>How long a request waits, by default, for the headers or for each read of the body.</summary>
    public static readonly TimeSpan DefaultStall = TimeSpan.FromSeconds(60);

    private const int BufferSize = 81920;

    private readonly HttpClient _http = new(handler) { Timeout = Timeout.InfiniteTimeSpan };
    private readonly TimeSpan _stall = stall ?? DefaultStall;

    /// <summary>The handler of the real requests: no redirect followed by itself, no cookies, nothing decompressed.</summary>
    public static SocketsHttpHandler Handler() => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = true,
        AutomaticDecompression = DecompressionMethods.None,
        ConnectTimeout = TimeSpan.FromSeconds(30),
    };

    public void Dispose() => _http.Dispose();

    /// <summary>The body at <paramref name="address"/>, refused when it is longer than <paramref name="limit"/> bytes.</summary>
    public async Task<byte[]> ReadAsync(Uri address, int limit, CancellationToken cancellation)
    {
        using var response = await GetAsync(address, cancellation);
        if (response.Content.Headers.ContentLength > limit)
        {
            throw new UpdateRefusedException("The feed's file is larger than its bound");
        }

        using var buffer = new MemoryStream();
        await using (var body = await response.Content.ReadAsStreamAsync(cancellation))
        {
            await CopyAsync(body, buffer, limit, "The feed's file is larger than its bound", cancellation, _stall);
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// Writes the body at <paramref name="address"/> to <paramref name="path"/>, never more than <paramref name="size"/>
    /// bytes: a body that is longer is refused, and the file deleted, as it is on any failure.
    /// </summary>
    public async Task DownloadAsync(Uri address, string path, long size, CancellationToken cancellation)
    {
        var done = false;
        try
        {
            using var response = await GetAsync(address, cancellation);
            if (response.Content.Headers.ContentLength > size)
            {
                throw new UpdateRefusedException("A package is larger than its entry in the feed");
            }

            await using var body = await response.Content.ReadAsStreamAsync(cancellation);
            await using (var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous))
            {
                await CopyAsync(body, file, size, "A package is larger than its entry in the feed", cancellation, _stall);
                file.Flush(flushToDisk: true);
            }

            done = true;
        }
        finally
        {
            if (!done)
            {
                Delete(path);
            }
        }
    }

    /// <summary>Deletes a file if it is there; one that can't be deleted is left, for Velopack's next clean-up.</summary>
    public static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Velopack clears the packages' folder of what it does not keep at each download.
        }
    }

    /// <summary>
    /// The response to a GET of <paramref name="address"/>, its redirects followed by hand, each checked to be HTTPS before
    /// it is requested. A status that is not success is an <see cref="HttpRequestException"/>.
    /// </summary>
    private async Task<HttpResponseMessage> GetAsync(Uri address, CancellationToken cancellation)
    {
        var next = address;
        for (var redirects = 0; ; redirects++)
        {
            if (next.Scheme != Uri.UriSchemeHttps)
            {
                throw new UpdateRefusedException(redirects == 0 ? "The feed's address is not HTTPS" : "The feed redirected away from HTTPS");
            }

            HttpResponseMessage response;
            using (var request = new HttpRequestMessage(HttpMethod.Get, next))
            using (var headers = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            {
                headers.CancelAfter(_stall);
                try
                {
                    response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, headers.Token);
                }
                catch (OperationCanceledException e) when (!cancellation.IsCancellationRequested)
                {
                    throw new TimeoutException("The feed's host gave no answer in time", e);
                }
            }

            if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                var location = response.Headers.Location;
                response.Dispose();
                if (location is null || redirects == MaxRedirects)
                {
                    throw new UpdateRefusedException("The feed redirected too often, or to nowhere");
                }

                next = location.IsAbsoluteUri ? location : new Uri(next, location);
                continue;
            }

            try
            {
                response.EnsureSuccessStatusCode();
            }
            catch (HttpRequestException)
            {
                response.Dispose();
                throw;
            }

            return response;
        }
    }

    /// <summary>
    /// Copies <paramref name="body"/>, refusing it once it passes <paramref name="limit"/> bytes, so that nothing past the
    /// bound is written. A read that takes longer than <paramref name="stall"/> fails with a <see cref="TimeoutException"/>.
    /// </summary>
    public static async Task CopyAsync(Stream body, Stream target, long limit, string refusal, CancellationToken cancellation, TimeSpan? stall = null)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        using var read = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        try
        {
            long written = 0;
            while (true)
            {
                // Set again before each read, so that only a read that stalls, never a long download, runs out.
                read.CancelAfter(stall ?? Timeout.InfiniteTimeSpan);
                int count;
                try
                {
                    count = await body.ReadAsync(buffer.AsMemory(0, BufferSize), read.Token);
                }
                catch (OperationCanceledException e) when (!cancellation.IsCancellationRequested)
                {
                    throw new TimeoutException("The feed's host stopped sending", e);
                }

                if (count == 0)
                {
                    return;
                }

                written += count;
                if (written > limit)
                {
                    throw new UpdateRefusedException(refusal);
                }

                await target.WriteAsync(buffer.AsMemory(0, count), cancellation);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
