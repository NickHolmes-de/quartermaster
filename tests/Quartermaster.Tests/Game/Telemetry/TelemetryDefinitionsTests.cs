using Quartermaster.Game;
using Quartermaster.Game.Telemetry;
using Quartermaster.Logging;
using static Quartermaster.Tests.Game.Telemetry.Protobuf.Descriptors;

namespace Quartermaster.Tests.Game.Telemetry;

public sealed class TelemetryDefinitionsTests : IDisposable
{
    private const string VehicleState = "sc.game.telemetry.v1.VehicleState";

    private readonly string _root = Directory.CreateTempSubdirectory("telemetry-").FullName;
    private readonly StringWriter _logText = new();
    private readonly GameInstall _live;
    private readonly string _cacheFolder;
    private readonly TelemetryDefinitions _definitions;

    public TelemetryDefinitionsTests()
    {
        _live = new GameInstall(Path.Combine(_root, "StarCitizen", "LIVE"), "LIVE");
        Directory.CreateDirectory(Path.GetDirectoryName(TelemetryDefinitions.ExecutablePath(_live))!);
        _cacheFolder = Path.Combine(_root, "app", "cache");
        _definitions = new TelemetryDefinitions(_cacheFolder, new AppLog(_logText, TimeProvider.System, profile: null));
    }

    public void Dispose()
    {
        _logText.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Load_AnExeNotSeenBefore_IsReadAndCached()
    {
        WriteExe(gearNumber: 2, DateTime.UtcNow.AddDays(-1));

        var load = _definitions.Load(_live, CancellationToken.None);

        Assert.Equal(TelemetrySource.Executable, load.Source);
        Assert.NotNull(load.Schema.Service(TelemetryDefinitions.ServiceName));
        Assert.True(File.Exists(load.CachePath));
    }

    [Fact]
    public void Load_TheSameExeAgain_ComesFromTheCache()
    {
        WriteExe(gearNumber: 2, DateTime.UtcNow.AddDays(-1));
        _definitions.Load(_live, CancellationToken.None);

        var load = _definitions.Load(_live, CancellationToken.None);

        Assert.Equal(TelemetrySource.Cache, load.Source);
        Assert.Equal(2, load.Schema.Message(VehicleState)?.Field("gear")?.Number);
    }

    [Fact]
    public void Load_APatchThatRenumbersAField_ReadsTheExeAgainAndDropsTheStaleCache()
    {
        var written = DateTime.UtcNow.AddDays(-1);
        WriteExe(gearNumber: 2, written);
        var first = _definitions.Load(_live, CancellationToken.None);

        WriteExe(gearNumber: 5, written.AddHours(1));
        var load = _definitions.Load(_live, CancellationToken.None);

        Assert.Equal(TelemetrySource.Executable, load.Source);
        Assert.Equal(5, load.Schema.Message(VehicleState)?.Field("gear")?.Number);
        Assert.False(File.Exists(first.CachePath));
        Assert.Single(Directory.GetFiles(_cacheFolder));
    }

    [Fact]
    public void Load_ACacheThatDoesNotDecode_ReadsTheExeAgain()
    {
        WriteExe(gearNumber: 2, DateTime.UtcNow.AddDays(-1));
        var first = _definitions.Load(_live, CancellationToken.None);
        File.WriteAllBytes(first.CachePath!, [0x0A, 0x50, 0x01]);

        var load = _definitions.Load(_live, CancellationToken.None);

        Assert.Equal(TelemetrySource.Executable, load.Source);
        Assert.NotNull(load.Schema.Service(TelemetryDefinitions.ServiceName));
        Assert.Contains("WARN The cached telemetry definitions can't be read", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_ACacheWithoutTheService_ReadsTheExeAgain()
    {
        WriteExe(gearNumber: 2, DateTime.UtcNow.AddDays(-1));
        var first = _definitions.Load(_live, CancellationToken.None);

        // An empty file decodes to an empty set, as a power cut just after the move can leave it.
        File.WriteAllBytes(first.CachePath!, []);
        var load = _definitions.Load(_live, CancellationToken.None);

        Assert.Equal(TelemetrySource.Executable, load.Source);
        Assert.NotNull(load.Schema.Service(TelemetryDefinitions.ServiceName));
        Assert.Contains("The cached telemetry definitions lack the service", _logText.ToString(), StringComparison.Ordinal);

        // The cache written again holds the service.
        Assert.Equal(TelemetrySource.Cache, _definitions.Load(_live, CancellationToken.None).Source);
    }

    [Fact]
    public void Load_AnExeWithoutTheDefinitions_GivesASchemaInWhichEverythingIsMissing()
    {
        File.WriteAllBytes(TelemetryDefinitions.ExecutablePath(_live), new byte[4096]);

        var load = _definitions.Load(_live, CancellationToken.None);

        Assert.True(load.Schema.IsEmpty);
        Assert.Null(load.Schema.Service(TelemetryDefinitions.ServiceName));
        Assert.Null(load.Schema.FieldPath("sc.game.telemetry.v1.TelemetryStreamResponse", "vehicle.gear"));
        Assert.Contains("telemetry is not available", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_NoExe_GivesAnEmptySchemaAndCachesNothing()
    {
        var load = _definitions.Load(_live, CancellationToken.None);

        Assert.Equal(TelemetrySource.None, load.Source);
        Assert.True(load.Schema.IsEmpty);
        Assert.False(Directory.Exists(_cacheFolder));
    }

    [Fact]
    public async Task LoadAsync_AnExe_GivesItsSchema()
    {
        WriteExe(gearNumber: 2, DateTime.UtcNow.AddDays(-1));

        var load = await _definitions.LoadAsync(_live, TestContext.Current.CancellationToken);

        Assert.NotNull(load.Schema.Service(TelemetryDefinitions.ServiceName));
    }

    private void WriteExe(int gearNumber, DateTime lastWriteUtc)
    {
        var (types, api) = TelemetryFiles(gearNumber);
        var path = TelemetryDefinitions.ExecutablePath(_live);
        byte[] filler = [.. Enumerable.Repeat((byte)0xCC, 1000 + gearNumber)];
        File.WriteAllBytes(path, [.. filler, .. types, 0, 0, .. api, 0, .. filler]);
        File.SetLastWriteTimeUtc(path, lastWriteUtc);
    }
}
