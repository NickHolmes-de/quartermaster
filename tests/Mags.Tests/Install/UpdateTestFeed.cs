using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Mags.Install;
using Velopack.Locators;

namespace Mags.Tests.Install;

/// <summary>An entry of a made-up feed, as <c>vpk</c> writes one into <c>releases.win.json</c>.</summary>
internal sealed record FeedEntry(string Version, byte[] Package, string Type = "Full", string PackId = "MagsApp")
{
    /// <summary>The SHA-256 the entry gives; the package's own unless set, and none when empty.</summary>
    public string? Sha256 { get; init; } = Convert.ToHexString(SHA256.HashData(Package));

    /// <summary>The size the entry gives; the package's own unless set.</summary>
    public long Size { get; init; } = Package.Length;

    public string FileName { get; init; } = $"{PackId}-{Version}-{(Type == "Delta" ? "delta" : "full")}.nupkg";

    public string Json =>
        $$"""{"PackageId":"{{PackId}}","Version":"{{Version}}","Type":"{{Type}}","FileName":"{{FileName}}","SHA1":"{{new string('0', 40)}}"{{(Sha256 is { Length: > 0 } sha ? $",\"SHA256\":\"{sha}\"" : string.Empty)}},"Size":{{Size}}}""";
}

/// <summary>
/// A made-up install, laid out as ADR 0045's, and a made-up feed beside it, in a temporary folder whose name holds
/// <see cref="Marker"/>, so that a test can look for it in the log.
/// </summary>
internal sealed class UpdateTestFeed : IDisposable
{
    /// <summary>A made-up word in every path of the install and the feed.</summary>
    public const string Marker = "Zq7MarkerQx";

    public UpdateTestFeed(string installedVersion = "0.4.1")
    {
        Root = Path.Combine(Path.GetTempPath(), $"{Marker}-{Path.GetRandomFileName()}");
        var current = Directory.CreateDirectory(Path.Combine(Root, "install", "current")).FullName;
        File.WriteAllText(Path.Combine(Root, "install", InstalledLocator.UpdateExeName), "");
        File.WriteAllText(Path.Combine(current, InstalledLocator.ManifestName), Nuspec(installedVersion));
        Packages = Directory.CreateDirectory(Path.Combine(Root, "install", "packages")).FullName;
        Folder = Directory.CreateDirectory(Path.Combine(Root, "feed")).FullName;
        Locator = new InstalledLocator(Path.Combine(current, "Mags.exe"), Process);
    }

    /// <summary>Stands in for the process, so that Velopack's updater is never started.</summary>
    public FakeProcess Process { get; } = new();

    public string Root { get; }

    /// <summary>The install's packages folder, where Velopack keeps what it downloads.</summary>
    public string Packages { get; }

    /// <summary>The feed's folder.</summary>
    public string Folder { get; }

    public InstalledLocator Locator { get; }

    /// <summary>The made-up host's feed address, with the marker in its host and path.</summary>
    public static string Address => $"https://{Marker.ToLowerInvariant()}.example/{Marker}/";

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    /// <summary>The feed's file for <paramref name="entries"/>.</summary>
    public static byte[] FeedFile(params FeedEntry[] entries) =>
        Encoding.UTF8.GetBytes($$"""{"Assets":[{{string.Join(',', entries.Select(e => e.Json))}}]}""");

    /// <summary>Writes the feed's file and each entry's package into the feed's folder.</summary>
    public void WriteFolder(params FeedEntry[] entries)
    {
        File.WriteAllBytes(Path.Combine(Folder, "releases.win.json"), FeedFile(entries));
        foreach (var entry in entries)
        {
            File.WriteAllBytes(Path.Combine(Folder, entry.FileName), entry.Package);
        }
    }

    /// <summary>Serves the feed's file and each entry's package from the made-up host.</summary>
    public static void Serve(FakeFeedHost host, params FeedEntry[] entries)
    {
        var address = new Uri(Address);
        host.Files[address.AbsolutePath + "releases.win.json"] = FeedFile(entries);
        foreach (var entry in entries)
        {
            host.Files[address.AbsolutePath + entry.FileName] = entry.Package;
        }
    }

    /// <summary>The files left in the packages folder, by name.</summary>
    public string[] PackageFiles() =>
        [.. Directory.GetFiles(Packages).Select(Path.GetFileName).Where(name => name != ".velopack_lock").Order().Cast<string>()];

    /// <summary>Puts a full package of <paramref name="version"/> into the packages folder, as the installer leaves one.</summary>
    public void InstallFullPackage(string version)
    {
        using var file = File.Create(Path.Combine(Packages, $"MagsApp-{version}-full.nupkg"));
        using var zip = new ZipArchive(file, ZipArchiveMode.Create);
        using var writer = new StreamWriter(zip.CreateEntry("MagsApp.nuspec").Open());
        writer.Write(Nuspec(version));
    }

    /// <summary><paramref name="length"/> made-up bytes of a package.</summary>
    public static byte[] Bytes(int length, byte seed = 1)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    private static string Nuspec(string version) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <package xmlns="http://schemas.microsoft.com/packaging/2010/07/nuspec.xsd">
          <metadata>
            <id>MagsApp</id>
            <title>Mags</title>
            <version>{version}</version>
            <channel>win</channel>
          </metadata>
        </package>
        """;
}

/// <summary>The process as Velopack sees it, which keeps each process it is asked to start, and starts none.</summary>
internal sealed class FakeProcess : IProcessImpl
{
    private readonly List<(string Path, string[] Arguments)> _started = [];

    /// <summary>Whether a start throws, as Windows refuses an executable it can't run.</summary>
    public bool FailToStart { get; set; }

    public IReadOnlyList<(string Path, string[] Arguments)> Started
    {
        get
        {
            lock (_started)
            {
                return [.. _started];
            }
        }
    }

    public string GetCurrentProcessPath() => Environment.ProcessPath ?? "Mags.exe";

    public uint GetCurrentProcessId() => (uint)Environment.ProcessId;

    public void StartProcess(string exePath, IEnumerable<string> args, string? workDir, bool showWindow)
    {
        if (FailToStart)
        {
            throw new System.ComponentModel.Win32Exception(2);
        }

        lock (_started)
        {
            _started.Add((exePath, [.. args]));
        }
    }

    public void Exit(int exitCode) => throw new InvalidOperationException("A test's process is never exited.");
}

/// <summary>A made-up HTTP host that serves <see cref="Files"/> by path and keeps every request it was sent.</summary>
internal sealed class FakeFeedHost : HttpMessageHandler
{
    private readonly List<HttpRequestMessage> _requests = [];

    /// <summary>The bodies served, by the address's path.</summary>
    public Dictionary<string, byte[]> Files { get; } = [];

    /// <summary>Answers a request in place of <see cref="Files"/> when it gives a response.</summary>
    public Func<HttpRequestMessage, Task<HttpResponseMessage?>>? Answer { get; set; }

    /// <summary>Whether a request waits, unanswered, until it is cancelled.</summary>
    public bool Held { get; set; }

    /// <summary>Set once the first request arrives.</summary>
    public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Whether bodies are sent with no length, so that only the bound stops a long one.</summary>
    public bool UnknownLength { get; set; }

    public IReadOnlyList<HttpRequestMessage> Requests
    {
        get
        {
            lock (_requests)
            {
                return [.. _requests];
            }
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (_requests)
        {
            _requests.Add(request);
        }

        Asked.TrySetResult();
        if (Held)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        if (Answer is not null && await Answer(request) is { } answer)
        {
            return answer;
        }

        return Files.TryGetValue(request.RequestUri!.AbsolutePath, out var body)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = UnknownLength ? new UnknownLengthContent(body) : new ByteArrayContent(body) }
            : new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    /// <summary>A body whose length is not known before it is read.</summary>
    private sealed class UnknownLengthContent(byte[] body) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(body).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
