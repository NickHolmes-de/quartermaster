using Quartermaster.App;
using Quartermaster.Logging;

namespace Quartermaster.Tests.App;

public sealed class AppPartsTests : IDisposable
{
    private readonly StringWriter _logText = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly AppLog _log;

    public AppPartsTests() => _log = new AppLog(_logText, TimeProvider.System, profile: null);

    public void Dispose()
    {
        _logText.Dispose();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void TryAcquire_ASecondTime_GivesNull()
    {
        var name = @"Local\Quartermaster.Tests." + Guid.NewGuid();

        using var first = SingleInstance.TryAcquire(name);
        using var second = SingleInstance.TryAcquire(name);

        Assert.NotNull(first);
        Assert.Null(second);
    }

    [Fact]
    public void TryAcquire_AfterTheFirstEnds_GivesTheGuardAgain()
    {
        var name = @"Local\Quartermaster.Tests." + Guid.NewGuid();
        SingleInstance.TryAcquire(name)!.Dispose();

        using var again = SingleInstance.TryAcquire(name);

        Assert.NotNull(again);
    }

    [Fact]
    public void Tooltip_ByState_NamesTheStateAndTheChannel()
    {
        Assert.Equal("Quartermaster: waiting for the game", AppStatus.Idle.Tooltip);
        Assert.Equal("Quartermaster: recording (LIVE)", new AppStatus(AppState.Recording, "LIVE").Tooltip);
        Assert.Equal("Quartermaster: recording", new AppStatus(AppState.Recording).Tooltip);
    }

    [Fact]
    public void Apply_Wanted_WritesTheQuotedPathOnceAndAgainWhenItMoved()
    {
        var key = new FakeRunKey();
        var startup = new StartWithWindows(key, @"C:\One\Quartermaster.exe", _log);

        Assert.True(startup.Apply(wanted: true));
        Assert.Equal("\"C:\\One\\Quartermaster.exe\"", key.Value);

        var moved = new StartWithWindows(key, @"C:\Two\Quartermaster.exe", _log);
        moved.Apply(wanted: true);
        Assert.Equal("\"C:\\Two\\Quartermaster.exe\"", key.Value);
        Assert.Contains("updated", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Apply_NotWanted_RemovesTheValueAndNeverWritesIt()
    {
        var key = new FakeRunKey { Value = "\"C:\\One\\Quartermaster.exe\"" };
        var startup = new StartWithWindows(key, @"C:\One\Quartermaster.exe", _log);

        startup.Apply(wanted: false);

        Assert.Null(key.Value);
    }

    [Fact]
    public void Apply_TheKeyRefuses_IsLoggedByTypeAndGivesFalse()
    {
        var startup = new StartWithWindows(new RefusingRunKey(), @"C:\One\Quartermaster.exe", _log);

        Assert.False(startup.Apply(wanted: true));
        Assert.Contains("UnauthorizedAccessException", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_NoFile_GivesTheDefaults()
    {
        var settings = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log).Load();

        Assert.True(settings.StartWithWindows);
        Assert.False(settings.Debug);
        Assert.Null(settings.GameFolder);
    }

    [Fact]
    public void Save_ThenLoad_GivesTheSameSettingsAndLeavesNoTemporaryFile()
    {
        var path = Path.Combine(_folder, SettingsStore.FileName);
        var store = new SettingsStore(path, _log);

        Assert.True(store.Save(new Settings { StartWithWindows = false, Debug = true, GameFolder = @"D:\Games\LIVE" }));
        var loaded = store.Load();

        Assert.False(loaded.StartWithWindows);
        Assert.True(loaded.Debug);
        Assert.Equal(@"D:\Games\LIVE", loaded.GameFolder);
        Assert.Equal([path], Directory.GetFiles(_folder));
    }

    [Fact]
    public void Load_ABrokenFile_GivesTheDefaultsLogsTheTypeAndLeavesTheFile()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, SettingsStore.FileName);
        File.WriteAllText(path, "{ not json");

        var settings = new SettingsStore(path, _log).Load();

        Assert.True(settings.StartWithWindows);
        Assert.Contains("JsonException", _logText.ToString(), StringComparison.Ordinal);
        Assert.Equal("{ not json", File.ReadAllText(path));
    }

    private sealed class RefusingRunKey : IRunKey
    {
        public string? Get(string name) => null;

        public void Set(string name, string value) => throw new UnauthorizedAccessException("Refused.");

        public void Remove(string name) => throw new UnauthorizedAccessException("Refused.");
    }
}
