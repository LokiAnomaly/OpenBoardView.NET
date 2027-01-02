using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Md3.Avalonia.Controls;
using OpenBoardView.Core;
using OpenBoardView.Desktop;

namespace OpenBoardView.Mobile;

/// <summary>The board fills the screen: search above it, pins in a sheet, everything else in a drawer.</summary>
public partial class MainView : UserControl
{
    private readonly BoardView _view = new();
    private readonly MdNavigationDrawer _drawer = new() { IsModal = true, DrawerWidth = 320 };
    private readonly MdSearchBar _search = new() { PlaceholderText = "Part or net name", ShowClearButton = true };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private readonly TextBlock _file = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Text = "No board open" };
    private readonly MdSegmentedButtonGroup _sides = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly MdButton _flip = new() { Variant = MdButtonVariant.Tonal, MinWidth = 88 };
    private bool _showingSides;
    private readonly SearchPanel _results = new();
    private readonly StackPanel _recentList = new() { Spacing = 4 };
    // Kept out of Android's cloud backup: board files are often not meant to leave the phone.
    private readonly RecentCopies _recent = new(
        Path.Combine(global::Android.App.Application.Context.NoBackupFilesDir!.AbsolutePath, "recent"));
    private TopLevel? _window;
    private readonly StackPanel _optionList = new() { Spacing = 4, IsVisible = false };
    private readonly string _optionsFile = Path.Combine(
        System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "view.txt");
    private ViewOptions _options = new();

    public MainView()
    {
        LoadOptions();
        var sheet = new PinSheet(_view);
        var sheetHolder = new Decorator { Child = sheet }; // hides the sheet while searching, whatever it holds

        // Search bar, with the menu in it.
        var menu = Icon(MdSymbolsLite.Menu, () =>
        {
            // Closing the drawer gives the focus back to whatever had it. Left in the search bar,
            // that brings up search again after Rotate and the rest.
            _view.Focus();
            FillOptions(); // the layers shown follow the board and the side
            _drawer.IsOpen = true;
        });
        var find = Icon(MdSymbolsLite.Search, Find);
        _search.LeadingContent = menu;
        _search.TrailingContent = find;
        _search.SearchSubmitted += (_, _) => Find();
        // The menu and search buttons are inside the bar, so their focus passes through here too.
        _search.GotFocus += (_, e) =>
        {
            if (ReferenceEquals(e.Source, _search)) Suggest();
        };
        _search.TextChanged += (_, _) =>
        {
            if (_results.IsVisible || _search.IsFocused) Suggest();
        };
        _results.Margin = new Thickness(8, 72, 8, 8);
        _results.MaxWidth = 560;
        _results.Picked += hit => Dispatcher.UIThread.Post(() => Pick(hit)); // the list is still handling the tap
        _results.Closed += CloseResults;
        _results.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty) sheetHolder.IsVisible = !_results.IsVisible;
        };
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
        board.Children.Add(_results);

        var page = new DockPanel();
        page.Children.Add(sheetHolder);
        page.Children.Add(board);

        _drawer.Content = page;
        _drawer.DrawerContent = Menu();
        Content = _drawer;

        // The sheet goes beside the board on a wide screen and below it on a tall one.
        SizeChanged += (_, e) =>
        {
            var wide = e.NewSize.Width > e.NewSize.Height;
            DockPanel.SetDock(sheetHolder, wide ? Dock.Right : Dock.Bottom);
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
        ActualThemeVariantChanged += (_, _) => ApplyOptions(); // the board follows the phone's theme
        _view.SideChanged += ShowSides;
        ShowSides();
        ShowRecent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this);
        if (_window is not null) _window.BackRequested += Back;
        ApplyOptions(); // the theme is only certain once the view is on screen
        MainActivity.IncomingArrived += OpenIncoming;
        OpenIncoming(); // the app may have been started by opening a file
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_window is not null) _window.BackRequested -= Back;
        MainActivity.IncomingArrived -= OpenIncoming;
        _window = null;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>The back button closes what is open over the board before it leaves the app.</summary>
    private void Back(object? sender, RoutedEventArgs e)
    {
        if (_drawer.IsOpen) _drawer.IsOpen = false;
        else if (_results.IsVisible) CloseResults();
        else return;
        e.Handled = true;
    }

    private void Suggest(FindKind? kind = null)
    {
        if (_view.Board is { } board) _results.Show(board, _search.Text?.Trim() ?? "", kind);
    }

    private void CloseResults()
    {
        _view.Focus(); // puts the keyboard away
        _results.Hide();
    }

    private void Pick(Hit hit)
    {
        CloseResults();
        if (hit.IsNet) _view.FindNet(hit.Name);
        else _view.FindPart(hit.Name);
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
        Add("Browse parts", MdButtonVariant.Tonal, () => Browse(FindKind.Parts));
        Add("Browse nets", MdButtonVariant.Tonal, () => Browse(FindKind.Nets));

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
            Padding = new Thickness(0, 0, 0, 12), // room for the scroll bar under the buttons, not across them
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        });

        Add("Rotate", MdButtonVariant.Tonal, () => _view.Rotate());
        Add("Mirror", MdButtonVariant.Tonal, _view.Mirror);
        Add("Clear selection", MdButtonVariant.Text, _view.ClearSelection);

        var options = new MdButton
        {
            Content = "View options", Variant = MdButtonVariant.Outlined, HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        options.Click += (_, _) =>
        {
            FillOptions();
            _optionList.IsVisible = !_optionList.IsVisible;
        };
        items.Children.Add(options);
        items.Children.Add(_optionList);
        items.Children.Add(_recentList);
        return new ScrollViewer { Content = items };
    }

    private void LoadOptions()
    {
        try
        {
            if (File.Exists(_optionsFile)) _options = ViewOptions.Parse(File.ReadAllText(_optionsFile));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        ApplyOptions();
    }

    private void SetOption(ViewOption option, bool on)
    {
        _options[option] = on;
        ApplyOptions();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_optionsFile)!);
            File.WriteAllText(_optionsFile, _options.ToString());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It holds until the app is closed.
        }
    }

    private void ApplyOptions()
    {
        (_view.ShowPins, _view.ShowPinNames, _view.ShowPartNames, _view.ShowNetWeb) = (_options[ViewOption.Pins],
            _options[ViewOption.PinNames], _options[ViewOption.PartNames], _options[ViewOption.NetWeb]);
        (_view.FillParts, _view.FillBoard) = (_options[ViewOption.PartFill], _options[ViewOption.BoardFill]);
        (_view.ShowTraces, _view.ShowVias, _view.ShowAreas) =
            (_options[ViewOption.Traces], _options[ViewOption.Vias], _options[ViewOption.Areas]);
        (_view.ZoomOnNet, _view.PartsOnNet) = (_options[ViewOption.ZoomOnNet], _options[ViewOption.PartsOnNet]);
        _view.SetColors(BoardColors.For(
            !_options[ViewOption.AlwaysDarkBoard] && ActualThemeVariant == ThemeVariant.Light));
    }

    /// <summary>The switches, with those for copper only when the board has it.</summary>
    private void FillOptions()
    {
        _optionList.Children.Clear();
        var board = _view.Board;

        MdSwitch Switch(object label, bool on, Action<bool> set)
        {
            var toggle = new MdSwitch { Content = label, IsChecked = on, HorizontalAlignment = HorizontalAlignment.Stretch };
            toggle.IsCheckedChanged += (_, _) => set(toggle.IsChecked == true);
            _optionList.Children.Add(toggle);
            return toggle;
        }
        void Option(string label, ViewOption option) => Switch(label, _options[option], on => SetOption(option, on));
        void Heading(string text) =>
            _optionList.Children.Add(new TextBlock { Text = text, Opacity = 0.75, Margin = new Thickness(0, 8, 0, 0) });

        Heading("Show");
        Option("Pins", ViewOption.Pins);
        Option("Pin names", ViewOption.PinNames);
        Option("Part names", ViewOption.PartNames);
        Option("Net web", ViewOption.NetWeb);
        Option("Filled parts", ViewOption.PartFill);
        Option("Filled board", ViewOption.BoardFill);
        Option("Keep the board dark", ViewOption.AlwaysDarkBoard);

        Heading("Selecting a net");
        Option("Zooms to it", ViewOption.ZoomOnNet);
        Option("Highlights its parts", ViewOption.PartsOnNet);

        if (board is null || board.Traces.Count == 0 && board.Vias.Count == 0 && board.Areas.Count == 0) return;
        Heading("Copper");
        Option("Traces", ViewOption.Traces);
        Option("Vias", ViewOption.Vias);
        if (board.Areas.Count > 0) Option("Filled areas", ViewOption.Areas);

        if (board.Layers.Count == 0) return;
        Heading("Layers");
        for (var i = 0; i < board.Layers.Count; i++)
        {
            var layer = i;
            var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            label.Children.Add(new Border
            {
                Width = 12, Height = 12, Background = new SolidColorBrush(_view.LayerColor(layer)),
                VerticalAlignment = VerticalAlignment.Center,
            });
            label.Children.Add(new TextBlock { Text = board.Layers[layer].Name });
            Switch(label, _view.LayerOn(layer), on => _view.SetLayer(layer, on));
        }
        void Layers(string text, bool? on)
        {
            var button = new MdButton { Content = text, Variant = MdButtonVariant.Text };
            button.Click += (_, _) =>
            {
                _view.SetAllLayers(on);
                Dispatcher.UIThread.Post(FillOptions); // this button is in the list being filled again
            };
            _optionList.Children.Add(button);
        }
        Layers("All layers", true);
        Layers("Follow the side shown", null);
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
        if (_view.Board is not { } board) return;
        if (name.Length > 0 && _view.Find(name))
        {
            CloseResults();
            return;
        }
        // Not a whole name: go to the only match, or leave the matches up to choose from.
        var hits = name.Length > 0 ? Searcher.Lookup(board, name, FindKind.All) : [];
        if (hits.Count == 1) Pick(hits[0]);
        else Suggest();
    }

    /// <summary>All the parts or all the nets, without the keyboard.</summary>
    private void Browse(FindKind kind)
    {
        if (_view.Board is null)
        {
            Say("Open a board first.");
            return;
        }
        _search.Text = "";
        Suggest(kind);
    }

    private void ShowRecent()
    {
        _recentList.Children.Clear();
        var files = _recent.List();
        if (files.Count == 0) return;
        _recentList.Children.Add(new TextBlock { Text = "Recent", Margin = new Thickness(0, 12, 0, 0) });
        MdButton Row(string text, Action click)
        {
            var button = new MdButton
            {
                Content = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis },
                Variant = MdButtonVariant.Text, HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            button.Click += (_, _) =>
            {
                _drawer.IsOpen = false;
                click();
            };
            _recentList.Children.Add(button);
            return button;
        }
        foreach (var path in files) Row(Path.GetFileName(path), () => _ = Load(path)); // it reports its own failures
        Row("Clear recent files", () =>
        {
            _recent.Clear();
            ShowRecent();
        });
    }

    private void Say(string text)
    {
        _status.Text = text;
        if (_status.Parent is Control box) box.IsVisible = true;
    }

    private async void Open()
    {
        try
        {
            if (TopLevel.GetTopLevel(this) is not { } window) return;
            // No filter: Android filters by media type, which board files do not have.
            var files = await window.StorageProvider.OpenFilePickerAsync(
                new FilePickerOpenOptions { Title = "Open a board file" });
            if (files.Count == 0) return;
            await OpenCopy(files[0].Name, files[0].OpenReadAsync);
        }
        catch (Exception e) // a damaged file must not close the app
        {
            Say($"Could not open the file: {e.Message}");
        }
    }

    /// <summary>Loads a board from a copy: the readers want a file, and what another app gives may not be one.</summary>
    private async Task OpenCopy(string name, Func<Task<Stream>> read)
    {
        name = Path.GetFileName(name);
        if (name is "" or "." or "..") name = "board";
        // A folder each, as a second file can arrive while one is still loading.
        var folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, name);
            await using (var from = await read())
            await using (var to = File.Create(path))
                await from.CopyToAsync(to);
            await Load(path);
        }
        catch (Exception e)
        {
            Say($"Could not open the file: {e.Message}");
        }
        finally
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
            catch (IOException) { }
        }
    }

    private async Task Load(string path)
    {
        var name = Path.GetFileName(path);
        try
        {
            Say($"Opening {name}…");
            var (board, warnings) = await Task.Run(() =>
            {
                var file = BoardLoader.Load(path);
                return (new Board(file), string.Join(" ", file.Warnings));
            });
            CloseResults();
            _search.Text = "";
            _view.Board = board;
            _file.Text = $"{name}\n{board.Components.Count(c => !c.IsTestPads)} parts, {board.Nets.Count} nets";
            Say(warnings.Length > 0 ? warnings : name);
        }
        catch (Exception e) // a damaged file must not close the app
        {
            Say($"Could not open the file: {e.Message}");
            return;
        }

        try
        {
            _recent.Keep(path);
            ShowRecent();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The board is open; it is only missing from the list, as when storage is full.
        }
    }
}
