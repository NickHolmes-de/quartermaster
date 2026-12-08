using System.ComponentModel;
using System.Diagnostics;
using Mags.App;
using Mags.Protocol;

namespace Mags.Tests.App;

public class LauncherTests
{
    private readonly List<ProcessStartInfo> _started = [];

    [Fact]
    public void OpenFolder_StartsExplorerOnTheQuotedFolder()
    {
        new Launcher(@"C:\App\Mags.exe", Start).OpenFolder(@"C:\Data\Mags");

        var info = Assert.Single(_started);
        Assert.Equal("explorer.exe", info.FileName);
        Assert.Equal("\"C:\\Data\\Mags\"", info.Arguments);
        Assert.False(info.UseShellExecute);
    }

    [Fact]
    public void OpenCommand_StartsTheExecutableWithTheCommandAndKeepOpen()
    {
        new Launcher(@"C:\App\Mags.exe", Start).OpenCommand("report");

        var info = Assert.Single(_started);
        Assert.Equal(@"C:\App\Mags.exe", info.FileName);
        Assert.Equal("report --keep-open", info.Arguments);
        Assert.True(info.UseShellExecute);
    }

    [Fact]
    public async Task RunAsync_StartsThisExecutableDirectlyWithNoWindowAndEachArgumentOnItsOwn()
    {
        var launcher = new Launcher(@"C:\App\Mags.exe", Start, (info, _) =>
        {
            _started.Add(info);
            return Task.FromResult(2);
        });

        var exitCode = await launcher.RunAsync(["game-data", "update", "--game-folder", @"C:\Games\Star Citizen\LIVE"], TestContext.Current.CancellationToken);

        Assert.Equal(2, exitCode);
        var info = Assert.Single(_started);
        Assert.Equal(@"C:\App\Mags.exe", info.FileName);
        Assert.Equal(@"C:\App", info.WorkingDirectory);
        Assert.Equal(["game-data", "update", "--game-folder", @"C:\Games\Star Citizen\LIVE"], info.ArgumentList);
        Assert.Equal("", info.Arguments);
        Assert.False(info.UseShellExecute);
        Assert.True(info.CreateNoWindow);
        Assert.True(info.RedirectStandardOutput);
        Assert.True(info.RedirectStandardError);
        Assert.True(info.RedirectStandardInput);
    }

    [Fact]
    public async Task RunAsync_WithNoExecutable_Throws()
    {
        var launcher = new Launcher(null, Start, (_, _) => Task.FromResult(0));

        await Assert.ThrowsAsync<InvalidOperationException>(() => launcher.RunAsync(["game-data"], TestContext.Current.CancellationToken));
    }

    [Fact]
    public void OpenCommand_WithNoExecutable_StartsNothing()
    {
        new Launcher(null, Start).OpenCommand("report");

        Assert.Empty(_started);
    }

    [Fact]
    public void OpenCommand_AWindowThatFailsToOpen_IsLeftForTheMenuToOfferAgain()
    {
        var launcher = new Launcher(@"C:\App\Mags.exe", _ => throw new Win32Exception(2));

        launcher.OpenCommand("label");
    }

    [Fact]
    public void OpenUi_StartsTheUiExecutableBesideThisOneWithoutTheShell()
    {
        var failure = new Launcher(@"C:\App\Mags.exe", Start).OpenUi(overlay: false);

        Assert.Null(failure);
        var info = Assert.Single(_started);
        Assert.Equal(@"C:\App\MagsUI.exe", info.FileName);
        Assert.Equal(@"C:\App", info.WorkingDirectory);
        Assert.Empty(info.Arguments);
        Assert.Empty(info.ArgumentList);
        Assert.False(info.UseShellExecute);
    }

    [Fact]
    public void OpenUi_Overlay_StartsTheUiWithTheOverlayArgument()
    {
        Assert.Null(new Launcher(@"C:\App\Mags.exe", Start).OpenUi(overlay: true));

        var info = Assert.Single(_started);
        Assert.Equal(@"C:\App\MagsUI.exe", info.FileName);
        Assert.Equal(["--overlay"], info.ArgumentList);
    }

    [Fact]
    public void OpenUi_APageNotActivated_StartsTheWindowWithBothArguments()
    {
        Assert.Null(new Launcher(@"C:\App\Mags.exe", Start).OpenUi(overlay: false, new AppMessage.ShowPage(SettingsPage.AnthropicKey), activate: false));

        Assert.Equal(["--page", "anthropicKey", "--no-activate"], Assert.Single(_started).ArgumentList);
    }

    [Fact]
    public void OpenUi_APageAtASection_GivesTheSectionAfterThePage()
    {
        Assert.Null(new Launcher(@"C:\App\Mags.exe", Start).OpenUi(overlay: false, new AppMessage.ShowPage(SettingsPage.KeyBindings, KeySection.OverlayHotkey)));

        Assert.Equal(["--page", "keyBindings", "--section", "overlayHotkey"], Assert.Single(_started).ArgumentList);
    }

    [Fact]
    public void OpenUi_OverlayWithAPage_GivesOnlyTheOverlayArgument()
    {
        Assert.Null(new Launcher(@"C:\App\Mags.exe", Start).OpenUi(overlay: true, new AppMessage.ShowPage(SettingsPage.General), activate: false));

        Assert.Equal(["--overlay"], Assert.Single(_started).ArgumentList);
    }

    [Fact]
    public void OpenUi_WithNoExecutable_StartsNothing()
    {
        Assert.Equal("the executable's folder is not known", new Launcher(null, Start).OpenUi(overlay: false));
        Assert.Empty(_started);
    }

    [Fact]
    public void OpenUi_NoUiExecutable_GivesWindowsErrorCode()
    {
        var launcher = new Launcher(@"C:\App\Mags.exe", _ => throw new Win32Exception(2));

        Assert.Equal("error 2", launcher.OpenUi(overlay: false));
    }

    private IDisposable? Start(ProcessStartInfo info)
    {
        _started.Add(info);
        return null;
    }
}
