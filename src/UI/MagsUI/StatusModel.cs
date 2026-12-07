using System.ComponentModel;
using MagsUI.Link;

namespace MagsUI;

/// <summary>
/// What the window shows, which it binds to with compiled bindings: the link's sentence, and the Callouts switch as the
/// background app last sent it. The switch can be used only while the app's state is known.
/// </summary>
internal sealed class StatusModel : INotifyPropertyChanged
{
    private string _status = new LinkState(new Reaching()).Text;
    private bool _calloutsKnown;
    private bool _calloutsOn;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised when the player flips the switch, with the state they asked for.</summary>
    public event Action<bool>? CalloutsRequested;

    /// <summary>The sentence that says whether the window reached the background app.</summary>
    public string Status
    {
        get => _status;
        set
        {
            if (_status == value)
            {
                return;
            }

            _status = value;
            Raise(nameof(Status));
        }
    }

    /// <summary>Whether the app has sent the callouts' state since the window last connected.</summary>
    public bool CalloutsKnown
    {
        get => _calloutsKnown;
        private set
        {
            if (_calloutsKnown == value)
            {
                return;
            }

            _calloutsKnown = value;
            Raise(nameof(CalloutsKnown));
        }
    }

    /// <summary>
    /// The switch: set by the binding when the player flips it, which asks the app for the change. The switch then
    /// shows what the app answers it wrote (<see cref="ShowCallouts"/>).
    /// </summary>
    public bool CalloutsOn
    {
        get => _calloutsOn;
        set
        {
            if (_calloutsOn == value)
            {
                return;
            }

            _calloutsOn = value;
            Raise(nameof(CalloutsOn));
            CalloutsRequested?.Invoke(value);
        }
    }

    /// <summary>Shows the callouts' state the app sent, without asking it for a change.</summary>
    public void ShowCallouts(bool on)
    {
        CalloutsKnown = true;
        PutCalloutsBack(on);
    }

    /// <summary>
    /// Puts the switch back to <paramref name="on"/> after a flip no app was connected to take, without asking for a
    /// change.
    /// </summary>
    public void PutCalloutsBack(bool on)
    {
        if (_calloutsOn == on)
        {
            return;
        }

        _calloutsOn = on;
        Raise(nameof(CalloutsOn));
    }

    /// <summary>The connection went: the switch waits for the app's state again.</summary>
    public void ForgetCallouts() => CalloutsKnown = false;

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
