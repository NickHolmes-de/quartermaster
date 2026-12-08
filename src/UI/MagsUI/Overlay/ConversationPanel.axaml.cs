using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace MagsUI.Overlay;

/// <summary>
/// The conversation panel's view (docs/overlay.md "The Conversation Panel and Typed Questions"), over
/// <see cref="ConversationPanelModel"/>: Enter in the field sends its question, and the history keeps at its end as lines
/// come, so that the latest answer is in sight.
/// </summary>
internal sealed partial class ConversationPanel : UserControl
{
    private bool _scrollPending;

    public ConversationPanel()
    {
        InitializeComponent();
        Question.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && DataContext is ConversationPanelModel model)
            {
                e.Handled = true;
                _ = model.Send();
            }
        };
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ConversationPanelModel model)
            {
                model.Lines.CollectionChanged += (_, _) => ScrollToEndLater();
            }
        };
    }

    /// <summary>
    /// Gives the field the focus, as the interactive mode opens, so that the player can type at once: once the window's
    /// activation has run and the field is laid out, since a window just shown and activated has neither yet.
    /// </summary>
    public void FocusField() => Dispatcher.UIThread.Post(() => Question.Focus(), DispatcherPriority.Input);

    /// <summary>
    /// Scrolls the history to its end once the lines have changed, one scroll for a whole history shown at once, and none
    /// while the panel is hidden, as in the always-on mode, so that no layout runs that nobody sees (ADR 0044).
    /// </summary>
    private void ScrollToEndLater()
    {
        if (_scrollPending || !IsEffectivelyVisible)
        {
            return;
        }

        _scrollPending = true;
        Dispatcher.UIThread.Post(
            () =>
            {
                _scrollPending = false;
                History.ScrollToEnd();
            },
            DispatcherPriority.Background);
    }
}
