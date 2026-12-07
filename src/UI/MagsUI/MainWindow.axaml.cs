using Avalonia.Controls;

namespace MagsUI;

/// <summary>
/// The settings window (ADR 0047): the pages in their order beside the page shown, the link's sentence above it, and the
/// first start's walk below it (<see cref="SettingsModel"/>).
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
