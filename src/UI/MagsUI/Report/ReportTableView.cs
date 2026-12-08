using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace MagsUI.Report;

/// <summary>
/// A report table's rows laid out in columns, each as wide as its widest cell, as the console's report pads them: a grid
/// built in code from <see cref="Table"/>, since its columns are known only as the table comes.
/// </summary>
internal sealed class ReportTableView : Grid
{
    public static readonly StyledProperty<ReportTableModel?> TableProperty =
        AvaloniaProperty.Register<ReportTableView, ReportTableModel?>(nameof(Table));

    static ReportTableView() => TableProperty.Changed.AddClassHandler<ReportTableView>((view, _) => view.Build());

    /// <summary>The table shown.</summary>
    public ReportTableModel? Table
    {
        get => GetValue(TableProperty);
        set => SetValue(TableProperty, value);
    }

    private void Build()
    {
        Children.Clear();
        ColumnDefinitions.Clear();
        RowDefinitions.Clear();
        if (Table is not { } table)
        {
            return;
        }

        HorizontalAlignment = HorizontalAlignment.Left;
        for (var column = 0; column < table.Columns; column++)
        {
            ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        }

        for (var row = 0; row < table.Rows.Count; row++)
        {
            RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var column = 0; column < table.Columns; column++)
            {
                var cell = new TextBlock
                {
                    Text = table.Rows[row][column],
                    Margin = new Thickness(0, 0, 20, 4),
                };
                SetRow(cell, row);
                SetColumn(cell, column);
                Children.Add(cell);
            }
        }
    }
}
