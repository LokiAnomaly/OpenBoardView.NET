using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using OpenBoardView.Core;
using OpenBoardView.Desktop;

namespace OpenBoardView.Mobile;

/// <summary>A viewer: open a board, look around it, search and tap.</summary>
public class MainView : UserControl
{
    private readonly BoardView _view = new();
    private readonly TextBox _search = new() { PlaceholderText = "Part or net name" };
    private readonly TextBlock _status = new()
    {
        Text = "Tap Open to load a board file.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 4),
    };
    private readonly ToggleButton _top, _bottom, _both, _split;

    public MainView()
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        T Add<T>(T button, string text, Action click) where T : Button
        {
            button.Content = text;
            button.MinHeight = button.MinWidth = 44; // big enough for a finger
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            button.VerticalContentAlignment = VerticalAlignment.Center;
            button.Click += (_, _) => { click(); ShowSides(); };
            buttons.Children.Add(button);
            return button;
        }

        Add(new Button(), "Open", Open);
        _top = Add(new ToggleButton(), "Top", () => _view.ShowSide(Side.Top));
        _bottom = Add(new ToggleButton(), "Bottom", () => _view.ShowSide(Side.Bottom));
        _both = Add(new ToggleButton(), "Both", () => _view.BothSides = !_view.BothSides);
        _split = Add(new ToggleButton(), "Side by side", () => _view.SideBySide = !_view.SideBySide);
        Add(new Button(), "Rotate", () => _view.Rotate());
        Add(new Button(), "Mirror", () => _view.Mirror());
        Add(new Button(), "Fit", _view.Fit);
        Add(new Button(), "Clear", _view.ClearSelection);

        var find = new Button { Content = "Find", MinHeight = 44, Margin = new Thickness(4, 0, 0, 0) };
        find.Click += (_, _) => Find();
        _search.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Find(); } };
        var search = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        DockPanel.SetDock(find, Dock.Right);
        search.Children.Add(find);
        search.Children.Add(_search);

        var bar = new StackPanel { Margin = new Thickness(4) };
        bar.Children.Add(new ScrollViewer
        {
            Content = buttons,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        });
        bar.Children.Add(search);

        var page = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        DockPanel.SetDock(_status, Dock.Bottom);
        page.Children.Add(bar);
        page.Children.Add(_status);
        page.Children.Add(_view);
        Content = page;

        _view.Status += text => _status.Text = text;
        _view.SideChanged += ShowSides;
        ShowSides();
    }

    private void ShowSides()
    {
        var one = !_view.BothSides && !_view.SideBySide;
        _top.IsChecked = one && !_view.BottomSide;
        _bottom.IsChecked = one && _view.BottomSide;
        _both.IsChecked = _view.BothSides;
        _split.IsChecked = _view.SideBySide;
    }

    private void Find()
    {
        var name = _search.Text?.Trim() ?? "";
        if (name.Length == 0) return;
        _view.Focus(); // puts the keyboard away
        if (!_view.Find(name)) _status.Text = $"No part or net named \"{name}\".";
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
            _status.Text = $"Opening {files[0].Name}…";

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
            _status.Text = $"{files[0].Name}: {board.Components.Count(c => !c.IsTestPads)} parts, {board.Nets.Count} nets. {warnings}";
        }
        catch (Exception e) // a damaged file must not close the app
        {
            _status.Text = $"Could not open the file: {e.Message}";
        }
        finally
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
            catch (IOException) { }
        }
    }
}
