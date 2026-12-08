using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;

namespace MagsUI.Pages;

/// <summary>
/// Key Bindings' Overlay Hotkey: the overlay's hotkey, picked by a press in the section's own field, which takes the focus while it waits and
/// reads only its own key events (DATA-27).
/// </summary>
internal sealed partial class OverlayHotkeyPage : UserControl
{
    private OverlayHotkeyModel? _model;

    public OverlayHotkeyPage()
    {
        InitializeComponent();
        Field.KeyDown += (_, e) =>
        {
            if (_model?.KeyPressed(e.PhysicalKey, e.KeyModifiers) == true)
            {
                e.Handled = true;
            }
        };
        Field.LostFocus += (_, _) => _model?.FieldLeft();
        DataContextChanged += (_, _) =>
        {
            if (_model is not null)
            {
                _model.PropertyChanged -= ModelChanged;
            }

            _model = DataContext as OverlayHotkeyModel;
            if (_model is not null)
            {
                _model.PropertyChanged += ModelChanged;
            }
        };
    }

    // The field takes the focus as the pick starts, so that the press reaches it and nothing else.
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OverlayHotkeyModel.Picking) && _model is { Picking: true })
        {
            Field.Focus(NavigationMethod.Pointer);
        }
    }
}
