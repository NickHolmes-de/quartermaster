using System.ComponentModel;
using System.Windows.Input;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// Game Data (ADR 0047, docs/locations.md "Knowing When to Update"): the store of places' build against the game's, as
/// the app sent them, and "Update game data", which asks the app to build the store again in a child process with the
/// game's folder it finds. It runs to its end, with no progress and no cancelling, and the page says how it ended.
/// </summary>
internal sealed class GameDataModel : PageModel, INotifyPropertyChanged
{
    private AppMessage.GameDataState? _state;

    /// <param name="actions">The action running, which disables the page's action and carries its end.</param>
    public GameDataModel(ActionModel actions)
        : base(SettingsPage.GameData)
    {
        Actions = actions;
        Update = new RelayCommand(() =>
        {
            if (CanAct)
            {
                UpdateRequested?.Invoke();
            }
        });
        actions.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(ActionModel.CanStart):
                case nameof(ActionModel.Running):
                    Raise(nameof(CanAct));
                    Raise(nameof(Updating));
                    break;
                case nameof(ActionModel.LastEnded):
                case nameof(ActionModel.LastRefused):
                    Raise(nameof(EndText));
                    break;
            }
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised when the player asks the app to update the game data.</summary>
    public event Action? UpdateRequested;

    /// <summary>The action running.</summary>
    public ActionModel Actions { get; }

    public ICommand Update { get; }

    /// <summary>Whether "Update game data" can be pressed: no action runs.</summary>
    public bool CanAct => Actions.CanStart;

    /// <summary>Whether the update runs.</summary>
    public bool Updating => Actions.Running == ActionKind.UpdateGameData;

    /// <summary>The store's build, or that there is none; empty before the app has said.</summary>
    public string StoreText => _state switch
    {
        null => "",
        { Channel: null } => "The game data is not loaded yet.",
        { StoreBuild: { } build, Channel: var channel } => $"The game data for {channel} is from build {build}.",
        { NeedsUpdate: true, Channel: var channel } => $"The game data for {channel} can't be read, or was never built.",
        { Channel: var channel } => $"There is no game data for {channel} yet.",
    };

    /// <summary>The game's build, or that it is not known; empty before the app has said.</summary>
    public string GameText => _state switch
    {
        null => "",
        { GameBuild: { } build } => $"The game is build {build}.",
        _ => "The game's build is known once it has started.",
    };

    /// <summary>Whether the game data needs updating, as the tray's note says.</summary>
    public string NeedText => _state switch
    {
        { NeedsUpdate: true } => "Update it, so that answers about places match the game.",
        { NeedsUpdate: false, StoreBuild: not null, GameBuild: not null } => "It matches the game.",
        _ => "",
    };

    /// <summary>How the last update ended, or why it did not start; empty when there is nothing to say.</summary>
    public string EndText => (Actions.LastEnded, Actions.LastRefused) switch
    {
        (_, { Kind: ActionKind.UpdateGameData, Reason: ActionRefusal.NoGameFolder }) =>
            "The game's folder is not found. Start the game, or set its folder in General, then try again.",
        (_, { Kind: ActionKind.UpdateGameData }) => "Something else is running. Try once it ends.",
        ({ Kind: ActionKind.UpdateGameData, Outcome: var outcome }, _) => outcome switch
        {
            ActionOutcome.Done => "The game data is updated.",
            ActionOutcome.NoGameArchive =>
                "The game's folder holds no Data.p4k, or is not a channel's folder, so nothing was updated. Check the folder in General.",
            ActionOutcome.Cancelled => "The app stopped before the update ended.",
            _ => "The update failed, and the game data stays as it was. The app's log says more.",
        },
        _ => "",
    };

    /// <summary>Shows the store's state the app sent; null while the window waits for it, as after it connected again.</summary>
    public void Show(AppMessage.GameDataState? state)
    {
        _state = state;
        Raise(nameof(StoreText));
        Raise(nameof(GameText));
        Raise(nameof(NeedText));
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
