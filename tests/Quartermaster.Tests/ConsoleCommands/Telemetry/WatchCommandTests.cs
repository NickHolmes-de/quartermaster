using Quartermaster.ConsoleCommands;
using Quartermaster.ConsoleCommands.Telemetry;
using Quartermaster.Game.Input;
using Quartermaster.Game.Telemetry;

namespace Quartermaster.Tests.ConsoleCommands.Telemetry;

public class WatchCommandTests
{
    [Fact]
    public void CtrlC_Disposed_RemovesTheHandlerItAdded()
    {
        using var stop = new CancellationTokenSource();
        var handlers = new List<ConsoleCancelEventHandler>();

        var ctrlC = new CtrlC(stop, handlers.Add, handler => handlers.Remove(handler));
        Assert.Single(handlers);
        ctrlC.Dispose();

        // A later Ctrl+C finds no handler that cancels the disposed source.
        Assert.Empty(handlers);
    }

    [Fact]
    public void CtrlC_Pressed_CancelsTheStopAndKeepsTheProcess()
    {
        using var stop = new CancellationTokenSource();
        var handlers = new List<ConsoleCancelEventHandler>();
        using var ctrlC = new CtrlC(stop, handlers.Add, handler => handlers.Remove(handler));
        var press = (ConsoleCancelEventArgs)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(ConsoleCancelEventArgs));

        Assert.Single(handlers)(null, press);

        Assert.True(stop.IsCancellationRequested);
        Assert.True(press.Cancel);
    }

    [Theory]
    [InlineData(FieldKind.Text, "Hello\u001b[31m", "00:01.5  player.name = Hello?[31m")]
    [InlineData(FieldKind.Enum, "LANDED‮", "00:01.5  player.name = LANDED?")]
    [InlineData(FieldKind.Text, null, "00:01.5  player.name missing")]
    public void Line_TheGamesText_IsCleaned(FieldKind kind, string? value, string expected)
    {
        Assert.Equal(expected, WatchCommand.Line(TimeSpan.FromSeconds(1.5), "player.name", kind, value));
    }

    [Fact]
    public void ActionLines_TheServicesNamesAndCategories_AreCleaned()
    {
        var lines = WatchCommand.ActionLines([new TriggerableAction("v_lights\u001b[2J", "Flight\u0007", Holdable: false), new TriggerableAction("v_ping", "", Holdable: true)]).ToList();

        Assert.Equal(["  Flight?: v_lights?[2J", "  (no category): v_ping (holdable)"], lines);
    }
}
