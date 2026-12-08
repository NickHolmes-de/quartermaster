using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Mags.Protocol;

namespace MagsUI.Pages;

/// <summary>
/// Key Bindings: its three sections, each the view its page had. A section asked for, as the overview's lines and the
/// tray's items ask, is scrolled to the top of the window's scroll viewer, once laid out.
/// </summary>
internal sealed partial class KeyBindingsPage : UserControl
{
    private KeyBindingsModel? _model;

    // Subscribed only while loaded, since the window builds a view each time the page is shown and the model outlives
    // them all, so that a view gone is never held by the model's event.
    public KeyBindingsPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            _model = DataContext as KeyBindingsModel;
            if (_model is not null)
            {
                _model.SectionAsked += ScrollToAsked;
            }

            ScrollToAsked();
        };
        Unloaded += (_, _) =>
        {
            if (_model is not null)
            {
                _model.SectionAsked -= ScrollToAsked;
                _model = null;
            }
        };
    }

    // Posted at the layout's priority, so that the sections have their places when the offset is worked out.
    private void ScrollToAsked() => Dispatcher.UIThread.Post(
        () =>
        {
            if (!IsLoaded || _model?.TakeAsked() is not { } section || this.FindAncestorOfType<ScrollViewer>() is not { Content: Visual content } scroller)
            {
                return;
            }

            Control target = section switch
            {
                KeySection.PushToTalk => PushToTalkSection,
                KeySection.ChatMuteKey => ChatMuteKeySection,
                _ => OverlayHotkeySection,
            };
            if (target.TranslatePoint(default, content) is { } top)
            {
                scroller.Offset = new Vector(scroller.Offset.X, top.Y);
            }
        },
        DispatcherPriority.Loaded);
}
