using System.Windows.Input;

namespace MagsUI;

/// <summary>A command that runs an action and can always run, so that a button binds to it with a compiled binding.</summary>
/// <param name="run">What the command does.</param>
internal sealed class RelayCommand(Action run) : ICommand
{
    // Never raised: the command can always run.
    public event EventHandler? CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object? parameter) => true;

    public void Execute(object? parameter) => run();
}
