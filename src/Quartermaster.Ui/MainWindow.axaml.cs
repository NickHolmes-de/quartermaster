using Avalonia.Controls;

namespace Quartermaster.Ui;

/// <summary>The UI's one window so far: it says whether it reached the background app.</summary>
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
