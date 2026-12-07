using System.ComponentModel;
using Quartermaster.Ui.Link;

namespace Quartermaster.Ui;

/// <summary>What the window shows: the link's sentence, which the window binds to with a compiled binding.</summary>
internal sealed class StatusModel : INotifyPropertyChanged
{
    private string _status = new LinkState(new Reaching()).Text;

    public event PropertyChangedEventHandler? PropertyChanged;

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
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
        }
    }
}
