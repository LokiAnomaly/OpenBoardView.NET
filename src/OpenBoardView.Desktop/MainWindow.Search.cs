using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

/// <summary>The original's search window: three names at once, with the matches listed as they are typed.</summary>
public partial class MainWindow
{
    private const int Listed = 30;
    private readonly List<(TextBox Box, ListBox Results, TextBlock Hint)> _queries = [];

    private sealed record Result(string Name, bool IsNet)
    {
        public override string ToString() => IsNet ? $"{Name}  (net)" : Name;
    }

    private void BuildSearchColumns()
    {
        for (var i = 0; i < 3; i++)
        {
            var box = new TextBox { PlaceholderText = $"Item #{i + 1}" };
            var hint = new TextBlock { Opacity = 0.6, IsVisible = false };
            var results = new ListBox { Height = 200, Background = Brushes.Transparent };
            box.TextChanged += (_, _) => ShowMatches(box, results, hint);
            results.SelectionChanged += (_, _) =>
            {
                if (results.SelectedItem is not Result result) return;
                // Posted, because filling in the box rebuilds this very list.
                Dispatcher.UIThread.Post(() => Pick(box, result));
            };
            var column = new StackPanel { Spacing = 4, Margin = new Avalonia.Thickness(0, 0, i < 2 ? 8 : 0, 0) };
            column.Children.Add(box);
            column.Children.Add(hint);
            column.Children.Add(results);
            Grid.SetColumn(column, i);
            SearchColumns.Children.Add(column);
            _queries.Add((box, results, hint));
        }
        SearchPanel.AddHandler(KeyDownEvent, OnSearchPanelKey, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private SearchMode Mode => PrefixMode.IsChecked == true ? SearchMode.Prefix
        : WholeMode.IsChecked == true ? SearchMode.Whole
        : SearchMode.Substring;

    private void OpenSearch()
    {
        if (View.Board is null) return;
        SearchPanel.IsVisible = true;
        Dispatcher.UIThread.Post(() => _queries[0].Box.Focus());
    }

    private void CloseSearch()
    {
        if (!SearchPanel.IsVisible) return;
        SearchPanel.IsVisible = false;
        foreach (var (box, _, _) in _queries) box.Text = "";
        View.Focus();
    }

    private void ShowMatches(TextBox box, ListBox results, TextBlock hint)
    {
        var query = box.Text?.Trim() ?? "";
        var found = new List<Result>();
        var suggested = false;
        if (View.Board is { } board && query.Length > 0)
        {
            var details = DetailsBox.IsChecked == true;
            if (SearchPartsBox.IsChecked == true)
                found.AddRange(Searcher.Parts(board, query, Mode, details, Listed).Select(p => new Result(p.Name, false)));
            if (SearchNetsBox.IsChecked == true)
                found.AddRange(Searcher.Nets(board, query, Mode, details, Listed).Select(n => new Result(n, true)));
            if (found.Count == 0)
            {
                if (SearchPartsBox.IsChecked == true)
                    found.AddRange(Searcher.Suggest(board.PartList().Select(p => p.Name), query).Select(n => new Result(n, false)));
                if (SearchNetsBox.IsChecked == true)
                    found.AddRange(Searcher.Suggest(board.Nets.Select(n => n.Key), query).Select(n => new Result(n, true)));
                suggested = true;
            }
        }
        results.ItemsSource = found;
        hint.IsVisible = suggested;
        hint.Text = found.Count == 0 ? "No match." : "Did you mean…";
    }

    private void Pick(TextBox box, Result result)
    {
        box.Text = result.Name;
        PinsBox.IsChecked = true;
        if (result.IsNet) View.FindNet(result.Name);
        else View.FindPart(result.Name);
    }

    private void OnSearchOption(object? sender, RoutedEventArgs e)
    {
        foreach (var (box, results, hint) in _queries) ShowMatches(box, results, hint);
    }

    /// <summary>Highlights every match of all three.</summary>
    private void OnSearchAll(object? sender, RoutedEventArgs e)
    {
        if (View.Board is not { } board) return;
        var parts = new List<Component>();
        var nets = new List<string>();
        var details = DetailsBox.IsChecked == true;
        foreach (var (box, _, _) in _queries)
        {
            var query = box.Text?.Trim() ?? "";
            if (SearchPartsBox.IsChecked == true) parts.AddRange(Searcher.Parts(board, query, Mode, details));
            if (SearchNetsBox.IsChecked == true) nets.AddRange(Searcher.Nets(board, query, Mode, details));
        }
        if (parts.Count == 0 && nets.Count == 0)
        {
            Info.Text = "Nothing matches.";
            return;
        }
        PinsBox.IsChecked = true; // results must not be hidden with the pins
        View.ShowFound(parts.Distinct().ToList(), nets.Distinct().ToList());
        CloseSearch();
    }

    private void OnSearchReset(object? sender, RoutedEventArgs e)
    {
        foreach (var (box, _, _) in _queries) box.Text = "";
        View.ClearSelection();
        _queries[0].Box.Focus();
    }

    private void OnSearchClose(object? sender, RoutedEventArgs e) => CloseSearch();

    private void OnSearchPanelKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.Source is TextBox) OnSearchAll(sender, e);
        else if (e.Key == Key.Escape) CloseSearch();
        else return;
        e.Handled = true;
    }
}
