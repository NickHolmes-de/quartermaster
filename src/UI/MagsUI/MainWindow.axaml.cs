using Avalonia.Controls;

namespace MagsUI;

/// <summary>
/// The UI's one window so far, the settings' placeholder: it says whether it reached the background app, and switches
/// the callouts through it.
/// </summary>
internal sealed partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    /// <summary>Shows the window, restored if it was minimised, and gives it the focus.</summary>
    public void BringForward()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }
}
