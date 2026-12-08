using System.ComponentModel;
using System.Globalization;
using Mags.Protocol;
using Mags.Protocol.Text;

namespace MagsUI.Report;

/// <summary>
/// One page of the report window: its notes and its tables as the background app sent them for the period asked for,
/// every cell cleaned (GAME-22), or a note alone while its figures are on their way.
/// </summary>
internal sealed class ReportPageModel(ReportPageName name, string title) : INotifyPropertyChanged
{
    private IReadOnlyList<string> _notes = [];
    private IReadOnlyList<ReportTableModel> _tables = [];

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Which of the report's pages it is.</summary>
    public ReportPageName Name { get; } = name;

    /// <summary>Its title, in the window's list and above it.</summary>
    public string Title { get; } = title;

    /// <summary>The page's notes, above its tables.</summary>
    public IReadOnlyList<string> Notes
    {
        get => _notes;
        private set
        {
            _notes = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Notes)));
        }
    }

    /// <summary>The page's tables, in order.</summary>
    public IReadOnlyList<ReportTableModel> Tables
    {
        get => _tables;
        private set
        {
            _tables = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Tables)));
        }
    }

    /// <summary>Shows <paramref name="note"/> alone, while the page has no figures to show.</summary>
    public void Wait(string note)
    {
        Notes = [note];
        Tables = [];
    }

    /// <summary>Shows the page the app sent, cleaned, with a note of the rows cut to fit the pipe's bound.</summary>
    public void Show(AppMessage.ReportPage page)
    {
        var notes = page.Notes.Select(UnsafeCharacters.Replace).ToList();
        if (page.RowsLeftOut > 0)
        {
            notes.Add(LeftOut(page.RowsLeftOut));
        }

        Notes = notes;
        Tables = [.. page.Tables.Select(ReportTableModel.Of)];
    }

    /// <summary>The note on the rows a page left out.</summary>
    public static string LeftOut(int rows) =>
        rows == 1
            ? "The last row is left out, since the page is too long to send. A month shows fewer."
            : $"The last {rows.ToString(CultureInfo.InvariantCulture)} rows are left out, since the page is too long to send. A month shows fewer.";
}

/// <summary>
/// A table of a report page as the window lays it out: its title and its rows, each cell cleaned (GAME-22), with a column
/// empty in every row left out, as the console's report leaves it out, so that it leaves no gap.
/// </summary>
/// <param name="Columns">How many columns each row has.</param>
internal sealed record ReportTableModel(string Title, IReadOnlyList<IReadOnlyList<string>> Rows, int Columns)
{
    /// <summary>The table the app sent, cleaned, with its empty columns left out and every row as wide as the widest.</summary>
    public static ReportTableModel Of(ReportTable table)
    {
        var widest = table.Rows.Count == 0 ? 0 : table.Rows.Max(row => row.Count);
        var kept = Enumerable.Range(0, widest)
            .Where(column => table.Rows.Any(row => column < row.Count && !string.IsNullOrEmpty(row[column])))
            .ToList();
        IReadOnlyList<IReadOnlyList<string>> rows =
        [
            .. table.Rows.Select(row => (IReadOnlyList<string>)[.. kept.Select(column => column < row.Count ? UnsafeCharacters.Replace(row[column]) : string.Empty)]),
        ];
        return new ReportTableModel(UnsafeCharacters.Replace(table.Title), rows, kept.Count);
    }
}
