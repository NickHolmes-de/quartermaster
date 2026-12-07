using System.Net;
using Mags.Install;

namespace Mags.Tests.Install;

public sealed class FeedDownloaderTests : IDisposable
{
    private readonly FakeFeedHost _host = new();
    private readonly FeedDownloader _downloader;
    private readonly string _file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public FeedDownloaderTests() => _downloader = new FeedDownloader(_host);

    public void Dispose()
    {
        _downloader.Dispose();
        File.Delete(_file);
    }

    [Fact]
    public async Task ReadAsync_AnAddressOverHttp_RefusedWithNoRequest()
    {
        await Assert.ThrowsAsync<UpdateRefusedException>(() => _downloader.ReadAsync(new Uri("http://feed.example/releases.win.json"), 100, CancellationToken.None));

        Assert.Empty(_host.Requests);
    }

    [Fact]
    public async Task ReadAsync_ARedirectToHttp_RefusedWithNoRequestOverHttp()
    {
        _host.Answer = request => Task.FromResult<HttpResponseMessage?>(Redirect("http://feed.example/releases.win.json"));

        await Assert.ThrowsAsync<UpdateRefusedException>(() => _downloader.ReadAsync(new Uri("https://feed.example/releases.win.json"), 100, CancellationToken.None));

        Assert.All(_host.Requests, request => Assert.Equal(Uri.UriSchemeHttps, request.RequestUri!.Scheme));
        Assert.Single(_host.Requests);
    }

    [Fact]
    public async Task ReadAsync_ARedirectToHttps_Followed()
    {
        _host.Files["/moved/releases.win.json"] = [1, 2, 3];
        _host.Answer = request => Task.FromResult(request.RequestUri!.AbsolutePath == "/releases.win.json" ? Redirect("/moved/releases.win.json") : null);

        var body = await _downloader.ReadAsync(new Uri("https://feed.example/releases.win.json"), 100, CancellationToken.None);

        Assert.Equal([1, 2, 3], body);
        Assert.Equal(2, _host.Requests.Count);
    }

    [Fact]
    public async Task ReadAsync_RedirectsWithoutEnd_RefusedAfterTheBound()
    {
        _host.Answer = request => Task.FromResult<HttpResponseMessage?>(Redirect("https://feed.example/again"));

        await Assert.ThrowsAsync<UpdateRefusedException>(() => _downloader.ReadAsync(new Uri("https://feed.example/"), 100, CancellationToken.None));

        Assert.Equal(FeedDownloader.MaxRedirects + 1, _host.Requests.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadAsync_ABodyOverTheBound_Refused(bool unknownLength)
    {
        _host.UnknownLength = unknownLength;
        _host.Files["/releases.win.json"] = new byte[101];

        await Assert.ThrowsAsync<UpdateRefusedException>(() => _downloader.ReadAsync(new Uri("https://feed.example/releases.win.json"), 100, CancellationToken.None));
    }

    [Fact]
    public async Task ReadAsync_AHostThatGivesNoAnswer_TimesOut()
    {
        _host.Held = true;
        using var downloader = new FeedDownloader(_host, TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAsync<TimeoutException>(() => downloader.ReadAsync(new Uri("https://feed.example/releases.win.json"), 100, CancellationToken.None));
    }

    [Fact]
    public async Task DownloadAsync_ABodyThatStalls_TimesOutWithNothingKept()
    {
        _host.Answer = _ => Task.FromResult<HttpResponseMessage?>(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StallingStream()) });
        using var downloader = new FeedDownloader(_host, TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAsync<TimeoutException>(() => downloader.DownloadAsync(new Uri("https://feed.example/MagsApp-0.4.2-full.nupkg"), _file, 1000, CancellationToken.None));

        Assert.False(File.Exists(_file));
    }

    [Fact]
    public async Task ReadAsync_AFailure_AnHttpRequestException()
    {
        _host.Answer = _ => Task.FromResult<HttpResponseMessage?>(new HttpResponseMessage(HttpStatusCode.InternalServerError));

        await Assert.ThrowsAsync<HttpRequestException>(() => _downloader.ReadAsync(new Uri("https://feed.example/releases.win.json"), 100, CancellationToken.None));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DownloadAsync_APackageOverItsSize_RefusedAndNothingKept(bool unknownLength)
    {
        _host.UnknownLength = unknownLength;
        _host.Files["/MagsApp-0.4.2-full.nupkg"] = new byte[1001];

        await Assert.ThrowsAsync<UpdateRefusedException>(() => _downloader.DownloadAsync(new Uri("https://feed.example/MagsApp-0.4.2-full.nupkg"), _file, 1000, CancellationToken.None));

        Assert.False(File.Exists(_file));
    }

    [Fact]
    public async Task DownloadAsync_APackageOfItsSize_WrittenWithNoHeaderSent()
    {
        _host.Files["/MagsApp-0.4.2-full.nupkg"] = [5, 6, 7];

        await _downloader.DownloadAsync(new Uri("https://feed.example/MagsApp-0.4.2-full.nupkg"), _file, 3, CancellationToken.None);

        Assert.Equal([5, 6, 7], await File.ReadAllBytesAsync(_file, CancellationToken.None));
        Assert.Empty(Assert.Single(_host.Requests).Headers);
    }

    private static HttpResponseMessage Redirect(string location) =>
        new(HttpStatusCode.Found) { Headers = { Location = new Uri(location, UriKind.RelativeOrAbsolute) } };

    /// <summary>A body that sends one byte, then nothing, until its read is cancelled.</summary>
    private sealed class StallingStream : Stream
    {
        private bool _sent;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (!_sent)
            {
                _sent = true;
                buffer.Span[0] = 1;
                return 1;
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
