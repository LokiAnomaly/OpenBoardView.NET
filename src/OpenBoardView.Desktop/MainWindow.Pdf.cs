using Avalonia.Controls;
using Avalonia.Threading;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

/// <summary>Searching the PDF from the board, and the board from the PDF.</summary>
public partial class MainWindow
{
    private CancellationTokenSource? _anySearches, _pdfSearches;
    private EvinceLink? _evince;

    private async void PdfSearch(string? term)
    {
        if (_config is null)
        {
            Info.Text = "Open a board file first.";
            return;
        }
        _evince ??= new EvinceLink(found => Dispatcher.UIThread.Post(() => SearchFromPdf(found)));
        try
        {
            Info.Text = await PdfLink.Search(_config.PdfPath, term, _settings.SumatraPath,
                _settings.PdfWholeWords, _settings.PdfCaseSensitive, _evince);
        }
        catch (Exception e) // nothing to do with the board, so it must not close the program
        {
            Info.Text = $"Could not search the PDF: {e.Message}";
        }
    }

    private void ListenForSearches()
    {
        _anySearches = Listen(SearchPipe.Name(null));
        ListenForPdf();
    }

    /// <summary>Lets "--reversesearch &lt;PDF&gt; &lt;name&gt;" reach the window that has that PDF's board open.</summary>
    private void ListenForPdf()
    {
        _pdfSearches?.Cancel();
        _pdfSearches = null;
        if (_smokeTest || _config is null || _config.PdfPath.Length == 0) return;
        try
        {
            _pdfSearches = Listen(SearchPipe.Name(_config.PdfPath));
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException)
        {
            Info.Text = $"Reverse search is not available for this PDF: {e.Message}";
        }
    }

    private CancellationTokenSource Listen(string name)
    {
        var stop = new CancellationTokenSource();
        _ = SearchPipe.Listen(name, term => Dispatcher.UIThread.Post(() => SearchFromPdf(term)), stop.Token,
            error => Dispatcher.UIThread.Post(() => Info.Text = $"Reverse search is not working: {error}"));
        return stop;
    }

    private void StopListening()
    {
        _anySearches?.Cancel();
        _pdfSearches?.Cancel();
        _evince?.Dispose();
    }

    private void SearchFromPdf(string term)
    {
        if (View.Board is not { } board) return;
        term = term.Trim();
        if (term.Length == 0)
        {
            View.ClearSelection();
            return;
        }
        var parts = Searcher.Parts(board, term, SearchMode.Whole, false);
        var nets = Searcher.Nets(board, term, SearchMode.Whole, false);
        if (parts.Count == 0 && nets.Count == 0)
        {
            Info.Text = $"No part or net named \"{term}\".";
            return;
        }
        Nav.SelectedIndex = 0;
        PinsBox.IsChecked = true;
        View.ShowFound(parts, nets);
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }
}
