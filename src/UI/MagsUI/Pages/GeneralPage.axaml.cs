using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace MagsUI.Pages;

/// <summary>
/// General: Start with Windows, and the game's folder, picked with the window's folder dialog, which the view opens,
/// since only it reaches the window's storage provider.
/// </summary>
internal sealed partial class GeneralPage : UserControl
{
    public GeneralPage() => InitializeComponent();

    // A dialog that fails, as the shell's can, leaves the page as it was, rather than ending the process from an
    // async void handler.
    private async void PickGameFolder(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not GeneralModel model || TopLevel.GetTopLevel(this)?.StorageProvider is not { CanPickFolder: true } storage)
        {
            return;
        }

        try
        {
            var picked = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "The game's folder", AllowMultiple = false });
            if (picked is [var folder, ..] && folder.TryGetLocalPath() is { } path)
            {
                model.GameFolderPicked(path);
            }
        }
        catch (Exception exception) when (exception is ExternalException or InvalidOperationException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            model.PickFailed();
        }
    }
}
