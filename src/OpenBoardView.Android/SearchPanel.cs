using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Md3.Avalonia.Controls;
using OpenBoardView.Core;

namespace OpenBoardView.Mobile;

/// <summary>The parts and nets that match what is typed in the search bar, or all of them, to tap and go to.</summary>
public class SearchPanel : Border
{
    private readonly MdSegmentedButtonGroup _kinds = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _note = new()
    {
        FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 4),
    };
    private readonly MdList _list = new();
    private Board? _board;
    private string _query = "";

    public SearchPanel()
    {
        IsVisible = false;
        CornerRadius = new CornerRadius(16);
        ClipToBounds = true;
        this.Bind(BackgroundProperty, this.GetResourceObservable("Md.Sys.Color.SurfaceContainerHigh.Brush"));

        foreach (var name in new[] { "All", "Parts", "Nets" })
            _kinds.Items.Add(new MdSegmentedButton { Content = name });
        _kinds.SelectedIndex = 0;
        _kinds.SelectionChanged += (_, _) => Fill();

        var close = new MdIconButton { Icon = new MdIcon { Glyph = MdSymbolsLite.Close } };
        close.Click += (_, _) => Closed?.Invoke();
        var header = new DockPanel { Margin = new Thickness(12, 8, 8, 0) };
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        header.Children.Add(new ScrollViewer
        {
            Content = _kinds,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        });

        // Rows are made only as they scroll into view: a board can have thousands of nets.
        _list.ItemTemplate = new FuncDataTemplate<Hit>((hit, _) =>
        {
            var row = new StackPanel { Spacing = 2 };
            row.Children.Add(new TextBlock { Text = hit?.Name, FontSize = 16, TextTrimming = TextTrimming.CharacterEllipsis });
            row.Children.Add(new TextBlock { Text = hit?.Detail, FontSize = 12, Opacity = 0.75, TextTrimming = TextTrimming.CharacterEllipsis });
            return row;
        });
        _list.SelectionChanged += (_, _) =>
        {
            if (_list.SelectedItem is Hit hit) Picked?.Invoke(hit);
        };

        var page = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(_note, Dock.Top);
        page.Children.Add(header);
        page.Children.Add(_note);
        page.Children.Add(_list);
        Child = page;
    }

    public event Action<Hit>? Picked;
    public event Action? Closed;

    /// <summary>Opens the panel, or updates it if it is open.</summary>
    /// <param name="kind">Which to list; left as it was when not given.</param>
    public void Show(Board board, string query, FindKind? kind = null)
    {
        (_board, _query) = (board, query);
        IsVisible = true;
        if (kind is { } chosen && (int)chosen != _kinds.SelectedIndex) _kinds.SelectedIndex = (int)chosen; // fills
        else Fill();
    }

    public void Hide()
    {
        IsVisible = false;
        _board = null;
        _list.ItemsSource = null;
    }

    private void Fill()
    {
        if (_board is null) return;
        var kind = (FindKind)Math.Max(_kinds.SelectedIndex, 0);
        var hits = Searcher.Lookup(_board, _query, kind);
        _note.Text = hits.Count == 1 ? "1 match" : $"{hits.Count} matches";
        if (hits.Count == 0)
        {
            hits = Searcher.Near(_board, _query, kind);
            _note.Text = hits.Count > 0 ? "Nothing of that name. Did you mean:" : "Nothing of that name.";
        }
        _list.ItemsSource = hits;
    }
}
