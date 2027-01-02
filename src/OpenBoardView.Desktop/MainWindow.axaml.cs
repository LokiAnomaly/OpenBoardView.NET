using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using OpenBoardView.Core;
using OpenBoardView.Core.Formats;

namespace OpenBoardView.Desktop;

public partial class MainWindow : Window
{
    private readonly string? _startFile;
    private readonly bool _smokeTest;
    private readonly Settings _settings = Settings.Load();
    private AnnotationStore? _notes;
    private NoteTarget? _note;
    private KeyMap _keys = new();
    private BoardConfig? _config;
    private Bitmap? _topPicture, _bottomPicture;
    private readonly Dictionary<string, TextBox> _keyBoxes = [];

    public MainWindow() : this(null, false) { }

    public MainWindow(string? startFile, bool smokeTest)
    {
        (_startFile, _smokeTest) = (startFile, smokeTest);
        InitializeComponent();
        _usualFont = FontFamily;
        _settings.Tuning ??= new Tuning();
        _settings.Tuning.Clamp();
        if (_settings.WindowWidth >= MinWidth && _settings.WindowHeight >= MinHeight)
            (Width, Height) = (_settings.WindowWidth, _settings.WindowHeight);
        BuildKeyRows();
        BuildColorRows();
        BuildSearchColumns();
        ShowVersion();
        ShowSettings();
        (View.ShowTraces, View.ShowVias) = (_settings.ShowTraces, _settings.ShowVias);
        View.ShowAreas = _settings.ShowAreas;
        View.NoteRequested += EditNote;
        View.SelectionChanged += ShowInfo;
        View.SideChanged += ShowSideButtons;
        InfoContent.LayoutUpdated += (_, _) => FitPinLists();
        InfoScroll.SizeChanged += (_, _) => FitPinLists();
        BoardArea.SizeChanged += (_, _) => FitInfoPanel();
        View.CursorMoved += OnCursorMoved;
        // Mica where Windows 11 offers it, otherwise the theme's normal background.
        TransparencyLevelHint = [WindowTransparencyLevel.Mica, WindowTransparencyLevel.None];
        View.Status += text => Info.Text = text;
        Nav.SelectedIndex = 0;
        KeyDown += OnShortcut;
        Activated += (_, _) => UpdateBackdrop(active: true);
        Deactivated += (_, _) => UpdateBackdrop(active: false);
        // The box handles Enter itself when its list is open, so ask for handled keys too.
        Search.AddHandler(KeyDownEvent, OnSearch, RoutingStrategies.Bubble, handledEventsToo: true);

        PartsFilter.TextChanged += (_, _) => FillParts();
        NetsFilter.TextChanged += (_, _) => FillNets();
        PartsList.DoubleTapped += (_, _) => ShowPart();
        NetsList.DoubleTapped += (_, _) => ShowNet();
        PartsList.KeyDown += (_, e) => { if (e.Key == Key.Enter) ShowPart(); };
        NetsList.KeyDown += (_, e) => { if (e.Key == Key.Enter) ShowNet(); };

        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        FillRecent();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        _closed = true;
        StopListening();
        if (_smokeTest) return;
        SaveRepair();
        KeepTabs();
        if (WindowState == WindowState.Normal)
            (_settings.WindowWidth, _settings.WindowHeight) = (ClientSize.Width, ClientSize.Height);
        if (InfoPanel.IsVisible) _settings.InfoPanelWidth = BoardArea.ColumnDefinitions[2].Width.Value;
        SaveSettings();
    }

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        UpdateBackdrop(IsActive);
        var loaded = await OpenStartBoards();
        if (!_smokeTest) return;
        // Used by the build: check that the window opens and draws the board.
        DispatcherTimer.RunOnce(() =>
        {
            Environment.ExitCode = loaded && View.HasDrawn ? 0 : 1;
            Console.WriteLine($"Smoke test: loaded={loaded} drawn={View.HasDrawn} backdrop={ActualTransparencyLevel}");
            Environment.Exit(Environment.ExitCode);
        }, TimeSpan.FromSeconds(3));
    }

    private void ShowVersion()
    {
        var program = typeof(MainWindow).Assembly;
        VersionText.Text = $"OpenBoardView {program.GetName().Version?.ToString(3)}";
        SettingsFolderText.Text = Settings.Folder;
        string Read(string name)
        {
            using var reader = new StreamReader(program.GetManifestResourceStream(name)!);
            return reader.ReadToEnd();
        }
        // The notice is written in Markdown; show it without the markup.
        var notice = string.Join("\n", Read("NOTICE.md").ReplaceLineEndings("\n").Split('\n')
            .Where(line => line != "```")
            .Select(line => line.TrimStart('#', ' ').Replace("`", "")));
        LicenseText.Text = $"{notice}\n\n{Read("LICENSE")}";
    }

    private async void OnOpenRepository(object? sender, RoutedEventArgs e) =>
        await Launcher.LaunchUriAsync(new Uri("https://github.com/LokiAnomaly/OpenBoardView.NET"));

    private async void OnOpenUpstream(object? sender, RoutedEventArgs e) =>
        await Launcher.LaunchUriAsync(new Uri("https://github.com/OpenBoardView/OpenBoardView"));

    private async void OnOpenSettingsFolder(object? sender, RoutedEventArgs e)
    {
        // Nothing has been saved yet on a first run.
        var folder = Directory.CreateDirectory(Settings.Folder);
        await Launcher.LaunchDirectoryInfoAsync(folder);
    }

    private void UpdateBackdrop(bool active)
    {
        var mica = ActualTransparencyLevel == WindowTransparencyLevel.Mica;
        Classes.Set("mica", mica && active);
        Classes.Set("solid", mica && !active);
    }

    /// <summary>Files being read, so that one asked for twice is read once.</summary>
    private readonly Dictionary<string, Task<BoardTab>> _reading = [];
    /// <summary>Counts what was asked to be shown; only the latest is, however long each takes to read.</summary>
    private int _showRequest;
    private bool _closed;

    /// <summary>Reads a board away from the window's thread, so that the window stays usable meanwhile.</summary>
    /// <param name="show">Whether to switch to it, or only to give it a tab.</param>
    private async Task<bool> LoadBoard(string path, bool remember = true, bool show = true)
    {
        var request = show ? ++_showRequest : 0;
        try
        {
            path = Path.GetFullPath(path);
            var tab = _tabs.FirstOrDefault(t => t.Path == path);
            if (tab is null)
            {
                if (!_reading.TryGetValue(path, out var reading))
                {
                    if (show) Info.Text = $"Opening {Path.GetFileName(path)}…";
                    uint[]? fzKey = FzReader.ParseKey(_settings.FzKey), caeKey = FzReader.ParseKey(_settings.CaeKey);
                    var xzzKey = XzzReader.ParseKey(_settings.XzzKey);
                    var file = path;
                    _reading[path] = reading = Task.Run(() => ReadBoard(file, fzKey, caeKey, xzzKey));
                }
                try { tab = await reading; }
                finally { _reading.Remove(path); }
                if (_closed) return false;
                // Another request for the same file may have added it already.
                if (_tabs.FirstOrDefault(t => t.Path == path) is { } added) tab = added;
                else
                {
                    _tabs.Add(tab);
                    FillTabs();
                }
            }
            _away.Remove(path); // back in reach, and closing it now should stick
            if (request == _showRequest) ShowTab(tab);
            else if (show) Info.Text = $"{Path.GetFileName(path)} is open in a tab.";
            if (remember && !_smokeTest) Remember(path);
            return true;
        }
        catch (Exception ex) // a damaged file must not close the program
        {
            if (!_closed) Info.Text = $"Could not open {Path.GetFileName(path)}: {ex.Message}";
            return false;
        }
    }

    private static BoardTab ReadBoard(string path, uint[]? fzKey, uint[]? caeKey, ulong xzzKey)
    {
        var file = BoardLoader.Load(path, fzKey, caeKey, xzzKey);
        return new BoardTab { Path = path, Board = new Board(file), Warnings = string.Join(" ", file.Warnings) };
    }

    private async void OnOpen(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open a board file",
            FileTypeFilter = [new FilePickerFileType("Board files") { Patterns = ["*.zip", "*.brd", "*.brd2", "*.cad", "*.fz", "*.cae", "*.bdv", "*.bvr", "*.bvr3", "*.cst", "*.asc", "*.bom", "*.pcb", "*.pcbdoc", "*.tvw", "*.kicad_pcb", "*.bv", "*.ipc", "*.356", "*.d356", "*.ipc356"] }, FilePickerFileTypes.All],
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) await LoadBoard(path);
    }

    private void OnSearch(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || string.IsNullOrWhiteSpace(Search.Text)) return;
        if (!View.Find(Search.Text.Trim())) Info.Text = $"No part or net named \"{Search.Text.Trim()}\".";
    }

    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        var control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        // Plain keys typed into a box are text.
        if (e.Source is TextBox && !control && !alt) return;
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var action = _keys.ActionFor(KeyName(e.Key), control, shift, alt);
        // Ctrl makes moving finer and Shift changes how a flip goes, on keys that have no use of their own with them.
        if (action is null && (control || shift) && !alt)
        {
            var plain = _keys.ActionFor(KeyName(e.Key), false);
            if (plain is "Flip" or "ZoomIn" or "ZoomOut" || plain?.StartsWith("Pan") == true) action = plain;
        }
        if (action is null) return;

        var step = (double)_settings.Tuning.PanStep / (control ? _settings.Tuning.PanModifier : 1);
        if (action == "Open") OnOpen(this, new RoutedEventArgs());
        else if (action == "Quit") Close();
        else if (action == "Search")
        {
            Nav.SelectedIndex = 0;
            OpenSearch();
        }
        else if (!BoardPage.IsVisible) return;
        else
        {
            switch (action)
            {
                case "Back": View.Back(); break;
                case "Measure":
                    MeasureButton.IsChecked = MeasureButton.IsChecked != true;
                    OnMeasure(this, new RoutedEventArgs());
                    break;
                case "SaveImage": OnSaveImage(this, new RoutedEventArgs()); break;
                case "NextTab": NextTab(); break;
                case "CloseTab": if (_tab is not null) CloseTab(_tab); break;
                case "Forward": View.Forward(); break;
                case "Flip": View.Flip(shift); break;
                case "Mirror": View.Mirror(); break;
                case "RotateCW": View.Rotate(); break;
                case "RotateCCW": View.Rotate(-1); break;
                case "Center": View.Fit(); break;
                case "TogglePins": PinsBox.IsChecked = PinsBox.IsChecked != true; break;
                case "InfoPanel": InfoBox.IsChecked = InfoBox.IsChecked != true; break;
                case "PanUp": View.Pan(0, step); break;
                case "PanDown": View.Pan(0, -step); break;
                case "PanLeft": View.Pan(step, 0); break;
                case "PanRight": View.Pan(-step, 0); break;
                case "ZoomIn": View.Zoom(1, control); break;
                case "ZoomOut": View.Zoom(-1, control); break;
                case "PartList": Nav.SelectedIndex = 1; break;
                case "NetList": Nav.SelectedIndex = 2; break;
                case "PdfSearch": OnPdfSearch(this, new RoutedEventArgs()); break;
                case "Clear":
                    View.ClearMeasure();
                    View.ClearSelection();
                    CloseSearch();
                    OnCancelNote(this, new RoutedEventArgs());
                    break;
                default: return;
            }
        }
        e.Handled = true;
    }

    /// <summary>The name the original gives a key.</summary>
    private static string KeyName(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => $"Keypad{(int)(key - Key.NumPad0)}",
        Key.Add => "KeypadAdd",
        Key.Subtract => "KeypadSubtract",
        Key.Multiply => "KeypadMultiply",
        Key.Divide => "KeypadDivide",
        Key.Decimal => "KeypadDecimal",
        Key.OemPeriod => "Period",
        Key.OemComma => "Comma",
        Key.OemMinus => "Minus",
        Key.OemPlus => "Equal",
        Key.OemQuestion => "Slash",
        Key.Enter => "Enter",
        Key.Left => "LeftArrow",
        Key.Right => "RightArrow",
        Key.Up => "UpArrow",
        Key.Down => "DownArrow",
        _ => key.ToString(),
    };

    private sealed record Entry(string Name, string Text)
    {
        public override string ToString() => Text;
    }

    private static string Pins(int count) => count == 1 ? "1 pin" : $"{count} pins";

    private void FillParts()
    {
        var parts = View.Board?.PartList(PartsFilter.Text?.Trim() ?? "") ?? [];
        PartsList.ItemsSource = parts
            .Select(p => new Entry(p.Name, $"{p.Name}    {Pins(p.Pins.Count)}    {p.Part.ManufacturerCode}{MarkText(p.Name)}"))
            .ToList();
        PartsCount.Text = View.Board is null ? "Open a board file first." : $"{parts.Count} parts";
    }

    private void FillNets()
    {
        FillVoltages();
        var nets = (View.Board?.NetList(NetsFilter.Text?.Trim() ?? "") ?? [])
            .Where(n => SelectedVoltage is not { } v || RailVoltage.Of(n.Key) == v).ToList();
        ShowRailsButton.IsEnabled = SelectedVoltage is not null && nets.Count > 0;
        NetsList.ItemsSource = nets.Select(n => new Entry(n.Key, $"{n.Key}    {Pins(n.Count())}{ReadingText(n.Key)}")).ToList();
        NetsCount.Text = View.Board is null ? "Open a board file first." : $"{nets.Count} nets";
    }

    private Board? _voltagesOf;
    private List<double> _voltages = [];
    private bool _fillingVoltages;

    private double? SelectedVoltage => VoltageBox.SelectedIndex > 0 ? _voltages[VoltageBox.SelectedIndex - 1] : null;

    private void FillVoltages()
    {
        if (VoltageBox.ItemsSource is not null && _voltagesOf == View.Board) return;
        _voltagesOf = View.Board;
        _voltages = (_voltagesOf?.NetList("") ?? []).Select(n => RailVoltage.Of(n.Key)).OfType<double>()
            .Distinct().Order().ToList();
        _fillingVoltages = true;
        VoltageBox.ItemsSource = _voltages.Select(v => FormattableString.Invariant($"{v} V")).Prepend("All voltages").ToList();
        VoltageBox.SelectedIndex = 0;
        _fillingVoltages = false;
    }

    private void OnVoltage(object? sender, SelectionChangedEventArgs e)
    {
        if (!_fillingVoltages) FillNets();
    }

    private void OnShowRails(object? sender, RoutedEventArgs e)
    {
        if (NetsList.ItemsSource is not IEnumerable<Entry> entries) return;
        var names = entries.Select(n => n.Name).ToList();
        Nav.SelectedIndex = 0;
        View.ShowFound([], names);
    }

    private void ShowPart()
    {
        if (PartsList.SelectedItem is not Entry entry) return;
        Nav.SelectedIndex = 0;
        View.FindPart(entry.Name);
    }

    private void ShowNet()
    {
        if (NetsList.SelectedItem is not Entry entry) return;
        Nav.SelectedIndex = 0;
        View.FindNet(entry.Name);
    }

    private void Remember(string path)
    {
        try { _settings.Remember(Path.GetFullPath(path)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Info.Text = $"Could not save the recent files: {e.Message}";
        }
        FillRecent();
    }

    private void FillRecent()
    {
        var menu = new MenuFlyout();
        foreach (var path in _settings.RecentFiles)
        {
            // A TextBlock, because a plain string would lose its underscores to access keys.
            var item = new MenuItem { Header = new TextBlock { Text = Path.GetFileName(path) } };
            ToolTip.SetTip(item, path);
            item.Click += async (_, _) => await LoadBoard(path);
            menu.Items.Add(item);
        }
        RecentButton.Flyout = menu;
        RecentButton.IsEnabled = _settings.RecentFiles.Count > 0;
    }

    private void OnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = e.DataTransfer.Formats.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetFiles()?.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        Nav.SelectedIndex = 0;
        _ = LoadBoard(path); // reports its own failures
    }

    private void OnFlip(object? sender, RoutedEventArgs e) => View.FlipPicture();
    private void OnTopSide(object? sender, RoutedEventArgs e) => View.ShowSide(Side.Top);
    private void OnBottomSide(object? sender, RoutedEventArgs e) => View.ShowSide(Side.Bottom);

    private void OnBothSides(object? sender, RoutedEventArgs e) => View.BothSides = !View.BothSides;

    private void OnSideBySide(object? sender, RoutedEventArgs e) => View.SideBySide = !View.SideBySide;

    private void ShowSideButtons()
    {
        // The layer boxes follow the side, unless set by hand.
        if (View.Board is { Layers.Count: > 0 } && _copperSide != (View.BottomSide, View.BothSides || View.SideBySide))
        {
            _copperSide = (View.BottomSide, View.BothSides || View.SideBySide);
            Avalonia.Threading.Dispatcher.UIThread.Post(ShowInfo);
        }

        TopSideButton.IsChecked = !View.BothSides && !View.SideBySide && !View.BottomSide;
        BottomSideButton.IsChecked = !View.BothSides && !View.SideBySide && View.BottomSide;
        BothSidesButton.IsChecked = View.BothSides;
        SideBySideButton.IsChecked = View.SideBySide;
    }
    private void OnRotate(object? sender, RoutedEventArgs e) => View.Rotate();
    private void OnMirror(object? sender, RoutedEventArgs e) => View.Mirror();
    private void OnFit(object? sender, RoutedEventArgs e) => View.Fit();
    private void OnRotateBack(object? sender, RoutedEventArgs e) => View.Rotate(-1);
    private void OnZoomIn(object? sender, RoutedEventArgs e) => View.Zoom(1);
    private void OnZoomOut(object? sender, RoutedEventArgs e) => View.Zoom(-1);
    private void OnClear(object? sender, RoutedEventArgs e) => View.ClearSelection();

    private void OnNavigate(object? sender, SelectionChangedEventArgs e)
    {
        // Also raised while the window is still being built.
        Control?[] pages = [BoardPage, PartsPage, NetsPage, FilesPage, SettingsPage, AboutPage];
        for (var i = 0; i < pages.Length; i++)
            if (pages[i] is { } page) page.IsVisible = Nav.SelectedIndex == i;
        ShowCounts();
    }

    /// <summary>The counts under the menu would repeat the info panel while that is on screen.</summary>
    private void ShowCounts()
    {
        if (CountsBox is not null && InfoPanel is not null && BoardPage is not null)
            CountsBox.IsVisible = !(BoardPage.IsVisible && InfoPanel.IsVisible);
    }

    private void EditNote(NoteTarget target)
    {
        _showRequest++; // a board that finishes loading must not take the note away
        _note = target;
        NoteTitle.Text = string.Join("  ", new[] { target.Existing is null ? "New note" : "Note", target.Part,
            target.Pin.Length > 0 ? $"pin {target.Pin}" : "", target.Net }.Where(t => t.Length > 0));
        NoteText.Text = target.Existing?.Note ?? "";
        DeleteNoteButton.IsVisible = target.Existing is not null;
        NotePanel.IsVisible = true;
        Dispatcher.UIThread.Post(() => NoteText.Focus());
    }

    private void OnSaveNote(object? sender, RoutedEventArgs e)
    {
        if (_note is not { } note || string.IsNullOrWhiteSpace(NoteText.Text)) return;
        var text = NoteText.Text.Trim();
        if (ChangeNotes(store =>
            {
                if (note.Existing is { } existing) store.Update(existing.Id, text);
                else store.Add(note.Side, note.X, note.Y, note.Net, note.Part, note.Pin, text);
            }))
            OnCancelNote(sender, e);
    }

    private void OnDeleteNote(object? sender, RoutedEventArgs e)
    {
        if (_note?.Existing is not { } existing) return;
        if (ChangeNotes(store => store.Remove(existing.Id))) OnCancelNote(sender, e);
    }

    private void OnCancelNote(object? sender, RoutedEventArgs e)
    {
        _note = null;
        NotePanel.IsVisible = false;
    }

    /// <summary>Makes a change and shows the notes as they are afterwards.</summary>
    private bool ChangeNotes(Action<AnnotationStore> change)
    {
        if (_notes is null) return false;
        try
        {
            change(_notes);
            View.Notes = _notes.Load();
            return true;
        }
        catch (Exception ex) // such as a read-only folder or a missing SQLite
        {
            Info.Text = ex.Message;
            return false;
        }
    }
}
