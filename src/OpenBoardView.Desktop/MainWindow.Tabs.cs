using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

/// <summary>Several boards open at once.</summary>
public partial class MainWindow
{
    private sealed class BoardTab
    {
        public required string Path { get; init; }
        public required Board Board { get; init; }
        public required string Warnings { get; init; }
        public BoardView.State? State { get; set; }
    }

    private readonly List<BoardTab> _tabs = [];
    private BoardTab? _tab;

    private void ShowTab(BoardTab tab)
    {
        if (_tab is not null && _tab != tab) _tab.State = View.SaveState();
        _tab = tab;
        var board = tab.Board;
        View.Board = board;
        if (tab.State is { } state) View.RestoreState(state);
        Title = $"{Path.GetFileName(tab.Path)} - OpenBoardView";
        Status.Text = $"{board.Components.Count(c => !c.IsTestPads)} parts\n{board.Pins.Count} pins";
        Info.Text = tab.Warnings;
        LoadRepair(tab.Path);
        FillParts();
        FillNets();
        Search.Text = "";
        Search.ItemsSource = board.PartList().Select(p => p.Name)
            .Concat(board.NetList().Select(n => n.Key)).Distinct().ToList();
        OnCancelNote(this, new Avalonia.Interactivity.RoutedEventArgs());
        CloseSearch();
        _notes = new AnnotationStore(tab.Path);
        ChangeNotes(_ => { });
        LoadBoardFiles(tab.Path);
        FillTabs();
        ShowInfo();
    }

    private void FillTabs()
    {
        TabBar.Children.Clear();
        TabBar.IsVisible = _tabs.Count > 1;
        foreach (var tab in _tabs)
        {
            var name = new ToggleButton
            {
                Content = Path.GetFileName(tab.Path),
                IsChecked = tab == _tab,
                Focusable = false,
            };
            ToolTip.SetTip(name, tab.Path);
            name.Click += (_, _) => { if (tab == _tab) FillTabs(); else ShowTab(tab); };
            var close = new Button { Content = "✕", Focusable = false, Margin = new Avalonia.Thickness(0, 0, 8, 0) };
            ToolTip.SetTip(close, "Close this board");
            close.Click += (_, _) => CloseTab(tab);
            TabBar.Children.Add(name);
            TabBar.Children.Add(close);
        }
    }

    /// <summary>The last board stays open.</summary>
    private void CloseTab(BoardTab tab)
    {
        if (_tabs.Count < 2) return;
        var at = _tabs.IndexOf(tab);
        _tabs.Remove(tab);
        if (tab != _tab) FillTabs();
        else
        {
            _tab = null;
            ShowTab(_tabs[Math.Min(at, _tabs.Count - 1)]);
        }
    }

    private void NextTab()
    {
        if (_tabs.Count > 1 && _tab is not null) ShowTab(_tabs[(_tabs.IndexOf(_tab) + 1) % _tabs.Count]);
    }
}
