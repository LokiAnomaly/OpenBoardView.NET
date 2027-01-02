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
        public Comparison? Comparison { get; set; }
    }

    private readonly List<BoardTab> _tabs = [];
    private BoardTab? _tab;

    /// <summary>Set while last time's boards are still being read, when the list of tabs is not complete.</summary>
    private bool _restoring;
    /// <summary>Last time's boards that cannot be reached now, which stay on the list, and that list.</summary>
    private readonly HashSet<string> _away = [];
    private List<string> _before = [];

    private void KeepTabs()
    {
        if (_restoring) return; // what was kept last time stays
        if (!_settings.ReopenTabs) _away.Clear(); // switching it off forgets them
        _settings.OpenTabs = _settings.ReopenTabs
            ? SavedTabs.Keeping(_before, _tabs.Select(t => t.Path).ToList(), _away)
            : [];
        _settings.ActiveTab = _settings.ReopenTabs ? _tab?.Path : null;
    }

    /// <summary>
    /// Opens the file given at startup, or else the board that was in front last time, and then the other tabs of
    /// last time behind it.
    /// </summary>
    /// <returns>Whether the file given at startup was opened.</returns>
    private async Task<bool> OpenStartBoards()
    {
        var saved = !_smokeTest && _settings.ReopenTabs ? _settings.OpenTabs.ToList() : [];
        var first = _startFile ?? (saved.Contains(_settings.ActiveTab ?? "") ? _settings.ActiveTab : saved.FirstOrDefault());
        var failed = new List<string>();
        var loaded = false;
        _restoring = saved.Count > 0;
        _before = saved;

        if (first is not null)
        {
            loaded = await LoadBoard(first, remember: _startFile is not null);
            if (!loaded) failed.Add(Info.Text ?? first);
        }
        if (!_smokeTest && !_closed) ListenForSearches();
        foreach (var path in saved.Where(p => p != first))
        {
            if (_closed) return false;
            if (!await LoadBoard(path, remember: false, show: false)) failed.Add(Info.Text ?? path);
        }
        if (_closed) return false;
        _away.UnionWith(saved.Where(p => _tabs.All(t => t.Path != p) && SavedTabs.OutOfReach(p)));

        // The tabs go back in the order they were in; ones opened meanwhile come after.
        var order = _tabs.OrderBy(t => saved.IndexOf(t.Path) is var at and >= 0 ? at : int.MaxValue).ToList();
        _tabs.Clear();
        _tabs.AddRange(order);
        _restoring = false;
        if (_tab is null && _tabs.Count > 0) ShowTab(_tabs[0]);
        else FillTabs();
        if (failed.Count > 0) Info.Text = string.Join(" ", failed);
        return loaded && _startFile is not null;
    }

    private void ShowTab(BoardTab tab)
    {
        _showRequest++; // a board still being read no longer comes to the front by itself
        // Also for the tab already in front, as setting the board again clears what the view holds.
        if (_tab is not null) _tab.State = View.SaveState();
        _tab = tab;
        var board = tab.Board;
        View.Board = board;
        View.Differences = tab.Comparison is { } c ? c.Diff.Outlines(c.IsNewer) : new Dictionary<string, DiffKind>();
        if (tab.State is { } state) View.RestoreState(state);
        else View.ResetOrientation(); // not turned the way the board before it was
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
