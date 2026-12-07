namespace Quartermaster.ConsoleCommands;

/// <summary>
/// Cancels a stop at Ctrl+C until disposed, when its handler is removed, so that a later Ctrl+C does not cancel a source
/// that is disposed. The process goes on, so that a command that holds a key lets it up first (docs/app-commands.md "The Console
/// Commands"). It is declared after the source, so that it is disposed first.
/// </summary>
internal sealed class CtrlC : IDisposable
{
    private readonly ConsoleCancelEventHandler _handler;
    private readonly Action<ConsoleCancelEventHandler> _remove;

    /// <param name="add">Adds the handler, as <c>Console.CancelKeyPress +=</c> does.</param>
    /// <param name="remove">Removes it, as <c>Console.CancelKeyPress -=</c> does.</param>
    public CtrlC(CancellationTokenSource stop, Action<ConsoleCancelEventHandler> add, Action<ConsoleCancelEventHandler> remove)
    {
        ArgumentNullException.ThrowIfNull(stop);
        ArgumentNullException.ThrowIfNull(add);
        _handler = (_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
        };
        _remove = remove;
        add(_handler);
    }

    /// <summary>Cancels <paramref name="stop"/> at the console's Ctrl+C or Ctrl+Break.</summary>
    public static CtrlC OnConsole(CancellationTokenSource stop) =>
        new(stop, handler => Console.CancelKeyPress += handler, handler => Console.CancelKeyPress -= handler);

    public void Dispose() => _remove(_handler);
}
