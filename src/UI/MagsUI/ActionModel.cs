using System.ComponentModel;
using System.Windows.Input;
using Mags.Protocol;

namespace MagsUI;

/// <summary>
/// The action the background app runs for the window, as the app last said (docs/app-pipe.md "The Actions"): its kind
/// and its progress while one runs, so that a page disables its actions while one runs and shows the one that does,
/// and the last one's end. The window starts no action itself: it asks the app, which says what runs.
/// </summary>
internal sealed class ActionModel : INotifyPropertyChanged
{
    private int? _id;
    private ActionKind? _running;
    private double? _share;
    private AppMessage.ActionEnded? _lastEnded;
    private AppMessage.ActionRefused? _lastRefused;

    public ActionModel() => Cancel = new RelayCommand(RequestCancel);

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised when the player cancels the action running, with its ID.</summary>
    public event Action<int>? CancelRequested;

    /// <summary>The kind of the action running; null when none runs.</summary>
    public ActionKind? Running
    {
        get => _running;
        private set
        {
            if (Set(ref _running, value, nameof(Running)))
            {
                Raise(nameof(CanStart));
            }
        }
    }

    /// <summary>Whether a page may start an action: none runs, since one runs at a time.</summary>
    public bool CanStart => _running is null;

    /// <summary>The share of the action running done, from 0 to 1; null before its first progress or with none running.</summary>
    public double? Share
    {
        get => _share;
        private set => Set(ref _share, value, nameof(Share));
    }

    /// <summary>The last action's end, for the page of its kind to say; null before one ends.</summary>
    public AppMessage.ActionEnded? LastEnded
    {
        get => _lastEnded;
        private set => Set(ref _lastEnded, value, nameof(LastEnded));
    }

    /// <summary>The last action asked for and not started, for the page of its kind to say; null when none was.</summary>
    public AppMessage.ActionRefused? LastRefused
    {
        get => _lastRefused;
        private set => Set(ref _lastRefused, value, nameof(LastRefused));
    }

    /// <summary>Cancels the action running.</summary>
    public ICommand Cancel { get; }

    /// <summary>Shows a message about the actions the app sent; any other message is ignored.</summary>
    public void Show(AppMessage message)
    {
        switch (message)
        {
            case AppMessage.ActionStarted started:
                if (_id != started.Id)
                {
                    Share = null;
                }

                _id = started.Id;
                Running = started.Kind;
                LastRefused = null;
                break;
            case AppMessage.ActionProgress { Step: ActionStep.Share share } progress when progress.Id == _id:
                Share = share.Value;
                break;
            case AppMessage.ActionEnded ended:
                // A refusal since another ran says nothing once one has ended.
                LastRefused = null;
                LastEnded = ended;
                if (ended.Id == _id)
                {
                    Forget();
                }

                break;
            case AppMessage.ActionRefused refused:
                LastRefused = refused;
                break;
        }
    }

    /// <summary>
    /// The connection went: no action is shown as running, since the app says again which runs as the window connects.
    /// </summary>
    public void Forget()
    {
        _id = null;
        Share = null;
        Running = null;
    }

    private void RequestCancel()
    {
        if (_id is { } id)
        {
            CancelRequested?.Invoke(id);
        }
    }

    private bool Set<T>(ref T field, T value, string name)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        Raise(name);
        return true;
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
