using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Md3.Avalonia.Controls;
using OpenBoardView.Core;
using OpenBoardView.Desktop;

namespace OpenBoardView.Mobile;

/// <summary>The board fills the screen: search above it, pins in a sheet, everything else in a drawer.</summary>
public class MainView : UserControl
{
    private readonly BoardView _view = new();
    private readonly MdNavigationDrawer _drawer = new() { IsModal = true, DrawerWidth = 320 };
    private readonly MdSearchBar _search = new() { PlaceholderText = "Part or net name", ShowClearButton = true };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private readonly TextBlock _file = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Text = "No board open" };
    private readonly MdSegmentedButtonGroup _sides = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly MdButton _flip = new() { Variant = MdButtonVariant.Tonal, MinWidth = 88 };
    private bool _showingSides;

    public MainView()
    {
        var sheet = new PinSheet(_view);

        // Search bar, with the menu in it.
        var menu = Icon(MdSymbolsLite.Menu, () =>
        {
            // Closing the drawer gives the focus back to whatever had it. Left in the search bar,
            // that brings up search again after Rotate and the rest.
            _view.Focus();
            _drawer.IsOpen = true;
        });
        var find = Icon(MdSymbolsLite.Search, Find);
        _search.LeadingContent = menu;
        _search.TrailingContent = find;
        _search.SearchSubmitted += (_, _) => Find();
        _search.VerticalAlignment = VerticalAlignment.Top;
        _search.Margin = new Thickness(8);
        _search.MaxWidth = 560;

        // The two things wanted all the time.
        var fit = new MdButton { Content = "Fit", Variant = MdButtonVariant.Tonal, MinWidth = 88 };
        fit.Click += (_, _) => _view.Fit();
        _flip.Click += (_, _) => _view.ShowSide(_view.BottomSide ? Side.Top : Side.Bottom);
        var quick = new StackPanel
        {
            Spacing = 8, Margin = new Thickness(12),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
        };
        quick.Children.Add(_flip);
        quick.Children.Add(fit);

        var note = new Border
        {
            Child = _status, Padding = new Thickness(12, 6), Margin = new Thickness(8), CornerRadius = new CornerRadius(8),
            MaxWidth = 320, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
        };
        note.Bind(Border.BackgroundProperty, note.GetResourceObservable("Md.Sys.Color.SurfaceContainerHigh.Brush"));
        _status.Text = "Open a board from the menu.";

        var board = new Grid();
        board.Children.Add(_view);
        board.Children.Add(_search);
        board.Children.Add(note);
        board.Children.Add(quick);

        var page = new DockPanel();
        page.Children.Add(sheet);
        page.Children.Add(board);

        _drawer.Content = page;
        _drawer.DrawerContent = Menu();
        Content = _drawer;

        // The sheet goes beside the board on a wide screen and below it on a tall one.
        SizeChanged += (_, e) =>
        {
            var wide = e.NewSize.Width > e.NewSize.Height;
            DockPanel.SetDock(sheet, wide ? Dock.Right : Dock.Bottom);
            sheet.Width = wide ? Math.Min(320, e.NewSize.Width * 0.4) : double.NaN;
            sheet.Height = wide ? double.NaN : e.NewSize.Height * 0.4;
            sheet.CornerRadius = wide ? new CornerRadius(20, 0, 0, 20) : new CornerRadius(20, 20, 0, 0);
        };

        _view.Status += text =>
        {
            _status.Text = text;
            note.IsVisible = text.Length > 0;
        };
        // Posted, because a tap in the sheet changes the selection while the list is still handling it.
        _view.SelectionChanged += () => Dispatcher.UIThread.Post(() =>
        {
            sheet.Fill();
            note.IsVisible = !sheet.IsVisible && !string.IsNullOrEmpty(_status.Text);
        });
        _view.SideChanged += ShowSides;
        ShowSides();
    }

    private static MdIconButton Icon(string glyph, Action click)
    {
        var button = new MdIconButton { Icon = new MdIcon { Glyph = glyph } };
        button.Click += (_, _) => click();
        return button;
    }

    private Control Menu()
    {
        var items = new StackPanel { Spacing = 8, Margin = new Thickness(16) };
        MdButton Add(string text, MdButtonVariant variant, Action click)
        {
            var button = new MdButton { Content = text, Variant = variant, HorizontalAlignment = HorizontalAlignment.Stretch };
            button.Click += (_, _) =>
            {
                _drawer.IsOpen = false;
                click();
            };
            items.Children.Add(button);
            return button;
        }

        items.Children.Add(new TextBlock { Text = "OpenBoardView.NET", FontSize = 20 });
        items.Children.Add(_file);
        Add("Open board", MdButtonVariant.Filled, Open);

        items.Children.Add(new TextBlock { Text = "View", Margin = new Thickness(0, 12, 0, 0) });
        foreach (var name in new[] { "Top", "Bottom", "Both", "Split" })
            _sides.Items.Add(new MdSegmentedButton { Content = name });
        _sides.SelectionChanged += (_, _) =>
        {
            if (_showingSides) return;
            switch (_sides.SelectedIndex)
            {
                case 0: _view.ShowSide(Side.Top); break;
                case 1: _view.ShowSide(Side.Bottom); break;
                case 2: _view.BothSides = true; break;
                case 3: _view.SideBySide = true; break;
            }
        };
        // Four segments are wider than the drawer, so they scroll sideways.
        items.Children.Add(new ScrollViewer
        {
            Content = _sides,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        });

        Add("Rotate", MdButtonVariant.Tonal, () => _view.Rotate());
        Add("Mirror", MdButtonVariant.Tonal, _view.Mirror);
        Add("Clear selection", MdButtonVariant.Text, _view.ClearSelection);
        return new ScrollViewer { Content = items };
    }

    private void ShowSides()
    {
        _showingSides = true;
        _sides.SelectedIndex = _view.SideBySide ? 3 : _view.BothSides ? 2 : _view.BottomSide ? 1 : 0;
        _showingSides = false;
        _flip.Content = _view.BothSides || _view.SideBySide ? "One side" : _view.BottomSide ? "Bottom" : "Top";
    }

    private void Find()
    {
        var name = _search.Text?.Trim() ?? "";
        if (name.Length == 0) return;
        _view.Focus(); // puts the keyboard away
        if (!_view.Find(name)) Say($"No part or net named \"{name}\".");
    }

    private void Say(string text)
    {
        _status.Text = text;
        if (_status.Parent is Control box) box.IsVisible = true;
    }

    private async void Open()
    {
        var folder = Path.Combine(Path.GetTempPath(), "board");
        try
        {
            if (TopLevel.GetTopLevel(this) is not { } window) return;
            // No filter: Android filters by media type, which board files do not have.
            var files = await window.StorageProvider.OpenFilePickerAsync(
                new FilePickerOpenOptions { Title = "Open a board file" });
            if (files.Count == 0) return;
            Say($"Opening {files[0].Name}…");

            // The readers want a file, and go by its extension; what the picker gives may be neither.
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, Path.GetFileName(files[0].Name));
            await using (var from = await files[0].OpenReadAsync())
            await using (var to = File.Create(path))
                await from.CopyToAsync(to);

            var (board, warnings) = await Task.Run(() =>
            {
                var file = BoardLoader.Load(path);
                return (new Board(file), string.Join(" ", file.Warnings));
            });
            _view.Board = board;
            _file.Text = $"{files[0].Name}\n{board.Components.Count(c => !c.IsTestPads)} parts, {board.Nets.Count} nets";
            Say(warnings.Length > 0 ? warnings : files[0].Name);
        }
        catch (Exception e) // a damaged file must not close the app
        {
            Say($"Could not open the file: {e.Message}");
        }
        finally
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
            catch (IOException) { }
        }
    }
}
