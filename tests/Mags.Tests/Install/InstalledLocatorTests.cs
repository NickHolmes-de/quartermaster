using Mags.Install;
using Velopack.Locators;
using Velopack.Logging;

namespace Mags.Tests.Install;

public sealed class InstalledLocatorTests : IDisposable
{
    private const string Manifest = """
        <?xml version="1.0" encoding="utf-8"?>
        <package xmlns="http://schemas.microsoft.com/packaging/2010/07/nuspec.xsd">
          <metadata>
            <id>MagsApp</id>
            <title>Mags</title>
            <version>0.4.1</version>
            <channel>win</channel>
          </metadata>
        </package>
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly DefaultProcessImpl _process = new(NullVelopackLogger.Instance);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void New_AnInstall_FindsItsFoldersIdVersionAndChannel()
    {
        var executable = Install(Manifest);

        var locator = new InstalledLocator(executable, _process);

        Assert.Equal("MagsApp", locator.AppId);
        Assert.Equal("0.4.1", locator.CurrentlyInstalledVersion?.ToString());
        Assert.Equal("win", locator.Channel);
        Assert.Equal(_root, locator.RootAppDir);
        Assert.Equal(Path.Combine(_root, "current"), locator.AppContentDir);
        Assert.Equal(Path.Combine(_root, "Update.exe"), locator.UpdateExePath);
        Assert.Equal(Path.Combine(_root, "packages"), locator.PackagesDir);
    }

    [Fact]
    public void New_AnInstall_LogsNowhereAndKeepsNoStagedId()
    {
        var locator = new InstalledLocator(Install(Manifest), _process);
        ((IVelopackLocator)locator).AddLogger(new ConsoleVelopackLogger());

        Assert.Same(NullVelopackLogger.Instance, locator.Log);
        Assert.Same(NullVelopackLogger.Instance, ((IVelopackLocator)locator).Log);
        Assert.Null(((IVelopackLocator)locator).GetOrCreateStagedUserId());
        Assert.Empty(Directory.GetFiles(_root, "*.log", SearchOption.AllDirectories));
    }

    [Fact]
    public void New_ACopyOutsideAnInstall_FindsNoInstall()
    {
        Directory.CreateDirectory(_root);

        var locator = new InstalledLocator(Path.Combine(_root, "Mags.exe"), _process);

        Assert.Null(locator.CurrentlyInstalledVersion);
        Assert.Null(locator.AppId);
        Assert.Null(locator.RootAppDir);
    }

    [Fact]
    public void New_NoUpdateExe_FindsNoInstall()
    {
        var executable = Install(Manifest);
        File.Delete(Path.Combine(_root, "Update.exe"));

        Assert.Null(new InstalledLocator(executable, _process).CurrentlyInstalledVersion);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not xml")]
    [InlineData("<package><metadata><id>MagsApp</id></metadata></package>")]
    [InlineData("<package><metadata><version>0.4.1</version></metadata></package>")]
    [InlineData("<package><metadata><id>MagsApp</id><version>not a version</version></metadata></package>")]
    public void New_AManifestMissingOrBroken_FindsNoInstall(string manifest)
    {
        var executable = Install(manifest);

        Assert.Null(new InstalledLocator(executable, _process).CurrentlyInstalledVersion);
    }

    /// <summary>Lays out ADR 0045's install under the test's root, and returns its executable's path.</summary>
    private string Install(string manifest)
    {
        var current = Directory.CreateDirectory(Path.Combine(_root, "current")).FullName;
        File.WriteAllText(Path.Combine(_root, "Update.exe"), "");
        File.WriteAllText(Path.Combine(current, InstalledLocator.ManifestName), manifest);
        return Path.Combine(current, "Mags.exe");
    }
}
