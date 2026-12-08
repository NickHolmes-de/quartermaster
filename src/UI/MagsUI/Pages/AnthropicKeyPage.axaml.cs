using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MagsUI.Pages;

/// <summary>
/// Anthropic Key: the masked field, whose key is kept straight in Credential Manager, and whether a key is set. The
/// field's text can't be copied or cut, and its undo is off in the markup (DATA-25); the TextBox has no drag of its text.
/// </summary>
internal sealed partial class AnthropicKeyPage : UserControl
{
    public AnthropicKeyPage()
    {
        InitializeComponent();

        // Handled, so that the key never reaches the clipboard, whatever the masked field's own rule is.
        KeyField.AddHandler(TextBox.CopyingToClipboardEvent, Refuse, RoutingStrategies.Bubble | RoutingStrategies.Tunnel);
        KeyField.AddHandler(TextBox.CuttingToClipboardEvent, Refuse, RoutingStrategies.Bubble | RoutingStrategies.Tunnel);
    }

    private static void Refuse(object? sender, RoutedEventArgs e) => e.Handled = true;
}
