using Quartermaster.ConsoleCommands.Telemetry;

namespace Quartermaster.Tests.ConsoleCommands.Telemetry;

public class WatchCommandTests
{
    [Fact]
    public void CtrlC_Disposed_RemovesTheHandlerItAdded()
    {
        using var stop = new CancellationTokenSource();
        var handlers = new List<ConsoleCancelEventHandler>();

        var ctrlC = new WatchCommand.CtrlC(stop, handlers.Add, handler => handlers.Remove(handler));
        Assert.Single(handlers);
        ctrlC.Dispose();

        // A later Ctrl+C finds no handler that cancels the disposed source.
        Assert.Empty(handlers);
    }
}
