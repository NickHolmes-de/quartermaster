using Avalonia.Controls;

namespace MagsUI;

/// <summary>
/// The settings window (docs/app-ui.md "The Settings Window"): the pages in their order beside the page shown, the link's
/// sentence above it, and the first start's walk below it (<see cref="SettingsModel"/>). Every page scrolls in one
/// scroll viewer, which goes back to the top as the page changes, so that a page never opens part-way down where the
/// last one was left.
/// </summary>
internal sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        PageContent.PropertyChanged += (_, e) =>
        {
            if (e.Property == ContentControl.ContentProperty)
            {
                PageScroll.ScrollToHome();
            }
        };
    }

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
