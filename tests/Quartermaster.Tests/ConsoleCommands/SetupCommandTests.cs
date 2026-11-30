using System.Net;
using System.Security.Cryptography;
using System.Text;
using Quartermaster.ConsoleCommands;
using Quartermaster.Voice.Recognition;

namespace Quartermaster.Tests.ConsoleCommands;

public sealed class SetupCommandTests : IDisposable
{
    private static readonly byte[] ModelBytes = Encoding.UTF8.GetBytes("a made-up speech model");
    private static readonly byte[] ArchiveBytes = Encoding.UTF8.GetBytes("a made-up archive");
    private static readonly string[] KokoroNames = ["model.onnx", "voices.bin", "tokens.txt", "lexicon-gb-en.txt"];

    private static readonly SetupFiles Files = new(
        Download("ggml-base.en.bin", ModelBytes, "https://models.example/ggml-base.en.bin"),
        Download("kokoro.tar.bz2", ArchiveBytes, "https://models.example/kokoro.tar.bz2"),
        "kokoro-v1",
        [.. KokoroNames.Select(n => Pin(n, Kokoro(n)))]);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "qm-setup-" + Guid.NewGuid().ToString("N"));
    private readonly StringWriter _output = new();
    private readonly FakeHost _host = new();
    private readonly FakeExtractor _extractor = new();

    public SetupCommandTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        _output.Dispose();
        _host.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task Run_TheModelMissing_FetchesAndKeepsIt()
    {
        PlaceKokoro();
        _host.Serve(Files.Model.Address, ModelBytes);

        Assert.Equal(0, await RunAsync("y"));

        Assert.Equal(ModelBytes, File.ReadAllBytes(Path.Combine(_folder, "ggml-base.en.bin")));
        Assert.Equal(1, _host.Requests);
        Assert.Contains("ggml-base.en.bin, 0 MB, from models.example", _output.ToString(), StringComparison.Ordinal);
        AssertNothingLeft();
    }

    [Fact]
    public async Task Run_AFileThatFailsItsPin_IsDeleted()
    {
        PlaceKokoro();
        _host.Serve(Files.Model.Address, Encoding.UTF8.GetBytes("another speech model"));

        Assert.Equal(1, await RunAsync("y"));

        Assert.False(File.Exists(Path.Combine(_folder, "ggml-base.en.bin")));
        Assert.Contains("not the file pinned, so it was deleted", _output.ToString(), StringComparison.Ordinal);
        AssertNothingLeft();
    }

    [Fact]
    public async Task Run_AFileThatFailsItsPin_IsReplacedByTheOnePinned()
    {
        PlaceKokoro();
        File.WriteAllText(Path.Combine(_folder, "ggml-base.en.bin"), "an old speech model");
        _host.Serve(Files.Model.Address, ModelBytes);

        Assert.Equal(0, await RunAsync("y"));

        Assert.Equal(ModelBytes, File.ReadAllBytes(Path.Combine(_folder, "ggml-base.en.bin")));
    }

    [Fact]
    public async Task Run_EveryFileInPlace_FetchesNothing()
    {
        PlaceKokoro();
        File.WriteAllBytes(Path.Combine(_folder, "ggml-base.en.bin"), ModelBytes);

        Assert.Equal(0, await RunAsync(string.Empty));

        Assert.Equal(0, _host.Requests);
        Assert.Contains("Nothing to fetch", _output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("n")]
    public async Task Run_AnswerNo_FetchesNothing(string answer)
    {
        Assert.Equal(1, await RunAsync(answer));

        Assert.Equal(0, _host.Requests);
        Assert.Contains("Nothing was fetched", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_RedirectedInput_FetchesNothing()
    {
        Assert.Equal(1, await RunAsync("y", interactive: false));

        Assert.Equal(0, _host.Requests);
        Assert.Contains("not from a file or a pipe", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_ALengthOverTheBound_IsRefused()
    {
        PlaceKokoro();
        _host.Serve(Files.Model.Address, [.. ModelBytes, 0]);

        Assert.Equal(1, await RunAsync("y"));

        Assert.False(File.Exists(Path.Combine(_folder, "ggml-base.en.bin")));
        Assert.Contains("larger than the file pinned", _output.ToString(), StringComparison.Ordinal);
        AssertNothingLeft();
    }

    [Fact]
    public async Task Run_ABodyOverTheBoundWithNoLength_IsCutAndDeleted()
    {
        PlaceKokoro();
        _host.Serve(Files.Model.Address, [.. ModelBytes, .. ModelBytes], sendLength: false);

        Assert.Equal(1, await RunAsync("y"));

        Assert.False(File.Exists(Path.Combine(_folder, "ggml-base.en.bin")));
        Assert.Contains("larger than the file pinned", _output.ToString(), StringComparison.Ordinal);
        AssertNothingLeft();
    }

    [Fact]
    public async Task Run_TheHostFails_KeepsNothing()
    {
        PlaceKokoro();
        _host.Serve(Files.Model.Address, [], HttpStatusCode.NotFound);

        Assert.Equal(1, await RunAsync("y"));

        Assert.Contains("not fetched, since the host answered 404", _output.ToString(), StringComparison.Ordinal);
        AssertNothingLeft();
    }

    [Fact]
    public async Task Run_KokoroMissing_UnpacksAndKeepsOnlyTheFilesThatPass()
    {
        File.WriteAllBytes(Path.Combine(_folder, "ggml-base.en.bin"), ModelBytes);
        _host.Serve(Files.Archive.Address, ArchiveBytes);
        _extractor.Tampered = "voices.bin";

        Assert.Equal(1, await RunAsync("y"));

        var kokoro = Path.Combine(_folder, "kokoro");
        Assert.Equal(["kokoro-v1/model.onnx", "kokoro-v1/voices.bin", "kokoro-v1/tokens.txt", "kokoro-v1/lexicon-gb-en.txt"], _extractor.Members);
        Assert.Equal(["lexicon-gb-en.txt", "model.onnx", "tokens.txt"], Directory.GetFiles(kokoro).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Contains("voices.bin: not the file pinned, so it was not kept", _output.ToString(), StringComparison.Ordinal);
        AssertNothingLeft();
    }

    [Fact]
    public async Task Run_EveryFileMissing_FetchesBothAndAsksOnce()
    {
        _host.Serve(Files.Model.Address, ModelBytes);
        _host.Serve(Files.Archive.Address, ArchiveBytes);

        Assert.Equal(0, await RunAsync("y"));

        Assert.Equal(2, _host.Requests);
        Assert.Equal(2, _output.ToString().Split("Download them?").Length);
        Assert.All(KokoroNames, n => Assert.True(File.Exists(Path.Combine(_folder, "kokoro", n))));
        AssertNothingLeft();
    }

    [Fact]
    public async Task Run_NoTar_FetchesOnlyTheModel()
    {
        _host.Serve(Files.Model.Address, ModelBytes);
        _extractor.Present = false;

        Assert.Equal(1, await RunAsync("y"));

        Assert.Equal(1, _host.Requests);
        Assert.Contains("tar.exe is not on this PC", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_ADownloadLeftByACrash_IsCleared()
    {
        PlaceKokoro();
        File.WriteAllBytes(Path.Combine(_folder, "ggml-base.en.bin"), ModelBytes);
        File.WriteAllText(Path.Combine(_folder, "ggml-base.en.bin.abc" + ModelDownloader.PartExtension), "half");
        Directory.CreateDirectory(Path.Combine(_folder, "kokoro-setup.abc"));

        await RunAsync(string.Empty);

        AssertNothingLeft();
    }

    [Fact]
    public async Task Run_AllInPlace_OffersTheClipsAndTheTestSpeech()
    {
        PlaceKokoro();
        File.WriteAllBytes(Path.Combine(_folder, "ggml-base.en.bin"), ModelBytes);
        var made = 0;
        var played = 0;

        await RunAsync("y\ny", makeClips: () => ++made, testSpeech: () => ++played);

        Assert.Equal(1, made);
        Assert.Equal(1, played);
    }

    private async Task<int> RunAsync(string answers, bool interactive = true, Func<int>? makeClips = null, Func<int>? testSpeech = null)
    {
        using var downloader = new ModelDownloader(_host);
        using var input = new StringReader(answers);
        var setup = new SetupCommand(Files, _folder, downloader, _extractor, interactive, input, _output);
        return await setup.RunAsync(makeClips ?? (() => 0), testSpeech ?? (() => 0), CancellationToken.None);
    }

    private void PlaceKokoro()
    {
        var kokoro = Path.Combine(_folder, "kokoro");
        Directory.CreateDirectory(kokoro);
        foreach (var name in KokoroNames)
        {
            File.WriteAllBytes(Path.Combine(kokoro, name), Kokoro(name));
        }
    }

    private void AssertNothingLeft()
    {
        Assert.Empty(Directory.GetFiles(_folder, "*" + ModelDownloader.PartExtension));
        Assert.Empty(Directory.GetDirectories(_folder, "kokoro-setup.*"));
    }

    private static byte[] Kokoro(string name) => Encoding.UTF8.GetBytes("made-up " + name);

    private static PinnedFile Pin(string name, byte[] bytes) => new(name, Convert.ToHexStringLower(SHA256.HashData(bytes)));

    private static PinnedDownload Download(string name, byte[] bytes, string address) => new(Pin(name, bytes), new Uri(address), bytes.Length);

    /// <summary>Serves made-up files by address, and counts the requests.</summary>
    private sealed class FakeHost : HttpMessageHandler
    {
        private readonly Dictionary<Uri, (byte[] Body, HttpStatusCode Status, bool SendLength)> _files = [];

        public int Requests { get; private set; }

        public void Serve(Uri address, byte[] body, HttpStatusCode status = HttpStatusCode.OK, bool sendLength = true) =>
            _files[address] = (body, status, sendLength);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            if (!_files.TryGetValue(request.RequestUri!, out var file))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });
            }

            HttpContent content = file.SendLength ? new ByteArrayContent(file.Body) : new StreamContent(new UnsizedStream(file.Body));
            return Task.FromResult(new HttpResponseMessage(file.Status) { Content = content, RequestMessage = request });
        }
    }

    /// <summary>A stream that can't say its length, as a chunked response's body can't.</summary>
    private sealed class UnsizedStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    /// <summary>Writes the made-up Kokoro files the members name, one of them tampered with if asked.</summary>
    private sealed class FakeExtractor : IArchiveExtractor
    {
        public bool Present { get; set; } = true;

        public string? Tampered { get; set; }

        public IReadOnlyList<string> Members { get; private set; } = [];

        public bool Available => Present;

        public void Extract(string archive, string folder, IReadOnlyList<string> members)
        {
            Assert.Equal(ArchiveBytes, File.ReadAllBytes(archive));
            Members = members;
            foreach (var member in members)
            {
                var path = Path.Combine(folder, member);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var name = Path.GetFileName(path);
                File.WriteAllBytes(path, name == Tampered ? Encoding.UTF8.GetBytes("tampered") : Kokoro(name));
            }
        }
    }
}
