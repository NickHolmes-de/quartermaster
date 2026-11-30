using Quartermaster.Game;
using Quartermaster.Game.Bindings;
using Quartermaster.Logging;
using static Quartermaster.Tests.Game.Bindings.BindingSamples;

namespace Quartermaster.Tests.Game.Bindings;

public sealed class BindingStoreTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bindings-").FullName;
    private readonly StringWriter _logText = new();
    private readonly GameInstall _live;
    private readonly string _file;
    private GameInstall? _install;

    public BindingStoreTests()
    {
        _live = new GameInstall(Path.Combine(_root, "StarCitizen", "LIVE"), "LIVE");
        _file = ActionMapsFile.PathIn(_live);
        _install = _live;
    }

    public void Dispose()
    {
        _logText.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Current_ThePlayersFile_IsMergedOverTheDefaults()
    {
        WriteFile(ActionMaps, DateTime.UtcNow);

        Assert.Equal(new KeyBinding("m", ModifierKeys.None), LandingGearBinding(Store()));
    }

    [Fact]
    public void Current_AFileReboundSinceTheLastUse_IsReadAgain()
    {
        var store = Store();
        var written = DateTime.UtcNow.AddMinutes(-1);
        WriteFile(ActionMaps, written);
        Assert.Equal(new KeyBinding("m", ModifierKeys.None), LandingGearBinding(store));

        WriteFile(ActionMapsRebound, written.AddSeconds(5));

        Assert.Equal(new KeyBinding("l", ModifierKeys.RightAlt), LandingGearBinding(store));
    }

    [Fact]
    public void Current_AFileUnchanged_IsNotReadAgain()
    {
        WriteFile(ActionMaps, DateTime.UtcNow);
        var store = Store();

        Assert.Same(store.Current, store.Current);
    }

    [Fact]
    public void Current_NoFileOrNoFolder_GivesTheDefaults()
    {
        var store = Store();
        Assert.Equal(new KeyBinding("n", ModifierKeys.None), LandingGearBinding(store));

        _install = null;

        Assert.Equal(new KeyBinding("n", ModifierKeys.None), LandingGearBinding(store));
    }

    [Fact]
    public void Current_AnotherChannel_ReadsItsFile()
    {
        WriteFile(ActionMaps, DateTime.UtcNow);
        var store = Store();
        Assert.Equal(new KeyBinding("m", ModifierKeys.None), LandingGearBinding(store));

        _install = new GameInstall(Path.Combine(_root, "StarCitizen", "PTU"), "PTU");

        Assert.Equal(new KeyBinding("n", ModifierKeys.None), LandingGearBinding(store));
    }

    [Fact]
    public void Current_AFileThatIsNotXml_KeepsTheBindingsReadBefore_AndIsTriedAgain()
    {
        var store = Store();
        var written = DateTime.UtcNow.AddMinutes(-1);
        WriteFile(ActionMaps, written);
        Assert.Equal(new KeyBinding("m", ModifierKeys.None), LandingGearBinding(store));

        File.WriteAllText(_file, "<ActionMaps><ActionProfiles>");
        File.SetLastWriteTimeUtc(_file, written.AddSeconds(5));
        Assert.Equal(new KeyBinding("m", ModifierKeys.None), LandingGearBinding(store));
        Assert.Contains("WARN The player's bindings can't be read", _logText.ToString(), StringComparison.Ordinal);

        WriteFile(ActionMapsRebound, written.AddSeconds(5));

        Assert.Equal(new KeyBinding("l", ModifierKeys.RightAlt), LandingGearBinding(store));
    }

    [Fact]
    public void Current_AFileThatCantBeRead_IsLoggedWithoutItsPathOrContent()
    {
        // DATA-6: a game folder outside the profile is not scrubbed, so its path must not reach the log, nor the file's text.
        _install = new GameInstall(Path.Combine(_root, "MARKERFOLDER", "LIVE"), "LIVE");
        var file = ActionMapsFile.PathIn(_install);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "<ActionMaps><MARKERTAG></ActionMaps>");
        var store = Store();

        Assert.Equal(new KeyBinding("n", ModifierKeys.None), LandingGearBinding(store));

        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddSeconds(5));
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal(new KeyBinding("n", ModifierKeys.None), LandingGearBinding(store));
        }

        var log = _logText.ToString();
        Assert.Contains("can't be read, so the ones read before are kept: XmlException", log, StringComparison.Ordinal);
        Assert.Contains("can't be read, so the ones read before are kept: IOException", log, StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", log, StringComparison.Ordinal);
    }

    private static KeyBinding? LandingGearBinding(BindingStore store) =>
        store.Current.Find(LandingGear.ActionMap, LandingGear.Name)?.Binding;

    private BindingStore Store() =>
        new(() => _install, Defaults, new AppLog(_logText, TimeProvider.System, profile: null));

    /// <summary>
    /// Writes a sample as the player's file, with a last-write time set, so that the test does not depend
    /// on the file system's resolution.
    /// </summary>
    private void WriteFile(string sample, DateTime lastWriteUtc)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        File.Copy(sample, _file, overwrite: true);
        File.SetLastWriteTimeUtc(_file, lastWriteUtc);
    }
}
