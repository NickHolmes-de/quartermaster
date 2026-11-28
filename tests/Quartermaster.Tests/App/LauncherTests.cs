using System.ComponentModel;
using System.Diagnostics;
using Quartermaster.App;

namespace Quartermaster.Tests.App;

public class LauncherTests
{
    private readonly List<ProcessStartInfo> _started = [];

    [Fact]
    public void OpenFolder_StartsExplorerOnTheQuotedFolder()
    {
        new Launcher(@"C:\App\Quartermaster.exe", Start).OpenFolder(@"C:\Data\Quartermaster");

        var info = Assert.Single(_started);
        Assert.Equal("explorer.exe", info.FileName);
        Assert.Equal("\"C:\\Data\\Quartermaster\"", info.Arguments);
        Assert.False(info.UseShellExecute);
    }

    [Fact]
    public void OpenCommand_StartsTheExecutableWithTheCommandAndKeepOpen()
    {
        new Launcher(@"C:\App\Quartermaster.exe", Start).OpenCommand("report");

        var info = Assert.Single(_started);
        Assert.Equal(@"C:\App\Quartermaster.exe", info.FileName);
        Assert.Equal("report --keep-open", info.Arguments);
        Assert.True(info.UseShellExecute);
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
        var launcher = new Launcher(@"C:\App\Quartermaster.exe", _ => throw new Win32Exception(2));

        launcher.OpenCommand("label");
    }

    private IDisposable? Start(ProcessStartInfo info)
    {
        _started.Add(info);
        return null;
    }
}
