using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Md3.Avalonia.Controls;
using OpenBoardView.Core;
using OpenBoardView.Desktop;

namespace OpenBoardView.Mobile;

/// <summary>What is on the selected net, or on the selected part, to tap and go to.</summary>
public class PinSheet : Border
{
    /// <summary>Ground has thousands of pins, far more than anyone scrolls through.</summary>
    private const int Most = 200;

    private const int MostLinks = 8;

    private readonly BoardView _view;
    private readonly TextBlock _title = new() { FontSize = 16, FontWeight = FontWeight.Medium, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _note = new() { FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap };
    private readonly MdButton _switch = new() { Variant = MdButtonVariant.Text };
    private readonly MdList _list = new();
    private Board? _board;
    /// <summary>Set to list the part's pins although a net is selected.</summary>
    private bool _showPart;
    private string? _listed;

    public PinSheet(BoardView view)
    {
        _view = view;
        IsVisible = false;
        this.Bind(BackgroundProperty, this.GetResourceObservable("Md.Sys.Color.SurfaceContainerLow.Brush"));

        var close = new MdIconButton { Icon = new MdIcon { Glyph = MdSymbolsLite.Close } };
        close.Click += (_, _) => _view.ClearSelection();
        var heading = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        heading.Children.Add(_title);
        heading.Children.Add(_note);

        var header = new DockPanel { Margin = new Thickness(16, 8, 8, 0) };
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(_switch, Dock.Right);
        header.Children.Add(close);
        header.Children.Add(_switch);
        header.Children.Add(heading);

        var page = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        page.Children.Add(header);
        page.Children.Add(_list);
        Child = page;

        _switch.Click += (_, _) => { _showPart = !_showPart; Fill(force: true); };
        _list.SelectionChanged += (_, _) =>
        {
            if (_list.SelectedItem is MdListItem { Tag: Pin pin }) _view.JumpTo(pin);
            else if (_list.SelectedItem is MdListItem { Tag: string next }) _view.FindNet(next);
        };
    }

    /// <summary>Follows the selection on the board.</summary>
    public void Fill(bool force = false)
    {
        var board = _view.Board;
        var net = _view.SelectedNet;
        var part = _view.SelectedPin is { } selected && board is not null ? board.ComponentOf(selected)
            : _view.SelectedParts.Count > 0 ? _view.SelectedParts[^1] : null;
        if (part is { IsTestPads: true }) part = null;
        if (board is null || net is null && part is null)
        {
            (IsVisible, _listed, _showPart) = (false, null, false);
            _list.Items.Clear();
            return;
        }
        IsVisible = true;

        var ofPart = part is not null && (net is null || _showPart);
        // Going from pin to pin of one list must not rebuild it, which would scroll it back to the top.
        var listed = ofPart ? $"part {part!.Name}" : $"net {net}";
        _switch.IsVisible = net is not null && part is not null;
        _switch.Content = ofPart ? "Net" : part?.Name;
        if (!force && listed == _listed && ReferenceEquals(board, _board)) return;
        (_listed, _board) = (listed, board);

        var rows = ofPart
            ? part!.Pins.OrderBy(p => p.Name ?? p.Number ?? "", NaturalOrder.Instance)
                .Select(p => (Pin: p, Head: $"Pin {p.Name ?? p.Number}", Text: p.Net.Length == 0 ? "(no net)" : p.Net)).ToList()
            : board.NetPins(net!)
                .Select(n => (n.Pin, Head: n.Label, Text: n.Pin.Side == Side.Both ? "Both sides" : $"{n.Pin.Side} side")).ToList();

        _title.Text = ofPart ? part!.Name : net;
        _note.Text = rows.Count > Most ? $"{rows.Count} pins, the first {Most} listed" : $"{rows.Count} pins";
        _list.Items.Clear();
        // Where the net probably goes on to, above the pins: it is what is looked for when tracing a fault.
        if (!ofPart)
            foreach (var link in board.SeriesLinks(net!).GroupBy(l => l.Net, StringComparer.OrdinalIgnoreCase).Take(MostLinks))
                _list.Items.Add(new MdListItem
                {
                    Headline = $"\u2192 {link.Key}",
                    SupportingText = $"May continue here, through {string.Join(", ", link.Select(l => l.Through.Name).Take(3))}" +
                                     (link.Count() > 3 ? ", \u2026" : ""),
                    Tag = link.Key,
                });
        foreach (var row in rows.Take(Most))
            _list.Items.Add(new MdListItem { Headline = row.Head, SupportingText = row.Text, Tag = row.Pin });
    }
}
