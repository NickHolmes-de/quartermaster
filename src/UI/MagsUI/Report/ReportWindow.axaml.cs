using System.ComponentModel;
using Avalonia.Controls;

namespace MagsUI.Report;

/// <summary>
/// The report window (docs/overlay.md "The Report Window"): a normal window of the UI process, read away from play, with
/// the periods and the pages beside the page shown (<see cref="ReportModel"/>). A page opens at its top. The model
/// outlives the window, so the window's handler on it is taken off as it closes, so that a closed window is freed.
/// </summary>
internal sealed partial class ReportWindow : Window
{
    private ReportModel? _model;

    public ReportWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Follow(DataContext as ReportModel);
        Closed += (_, _) => Follow(null);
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

    private void Follow(ReportModel? model)
    {
        if (_model is not null)
        {
            _model.PropertyChanged -= ModelChanged;
        }

        _model = model;
        if (_model is not null)
        {
            _model.PropertyChanged += ModelChanged;
        }
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReportModel.Current))
        {
            PageScroll.ScrollToHome();
        }
    }
}
