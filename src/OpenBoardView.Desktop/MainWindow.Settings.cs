using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using OpenBoardView.Core;
using OpenBoardView.Core.Formats;

namespace OpenBoardView.Desktop;

/// <summary>The settings page.</summary>
public partial class MainWindow
{
    /// <summary>Puts the saved settings into the controls and the view.</summary>
    private void ShowSettings()
    {
        FzKeyBox.Text = _settings.FzKey;
        CaeKeyBox.Text = _settings.CaeKey;
        XzzKeyBox.Text = _settings.XzzKey;
        SumatraBox.Text = _settings.SumatraPath;
        LightBox.IsChecked = _settings.LightBoard;
        ShowSizes();
        ShowBehaviour();
        ShowViewOptions();
        SetSidebar(_settings.SidebarCollapsed);
        ApplyColors();
        ShowColors();
        ApplyKeys();
    }

    private void ApplyColors() => View.SetColors(BoardColors.For(_settings.LightBoard, _settings.Colors));

    private void ApplyKeys()
    {
        _keys = new KeyMap(_settings.Keys);
        foreach (var (action, _, keys) in KeyMap.Defaults)
            _keyBoxes[action].Text = _settings.Keys.GetValueOrDefault(action, keys);
    }

    private void BuildKeyRows()
    {
        foreach (var (action, label, _) in KeyMap.Defaults)
        {
            var box = new TextBox();
            var name = new TextBlock { Text = label, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("220,*") };
            Grid.SetColumn(box, 1);
            row.Children.Add(name);
            row.Children.Add(box);
            KeysPanel.Children.Add(row);
            _keyBoxes[action] = box;
        }
    }

    private void OnSaveKeys(object? sender, RoutedEventArgs e)
    {
        _settings.Keys = KeyMap.Defaults
            .Select(d => (d.Action, Default: d.Keys, Text: _keyBoxes[d.Action].Text?.Trim() ?? ""))
            .Where(k => k.Text != k.Default)
            .ToDictionary(k => k.Action, k => k.Text);
        ApplyKeys();
        KeysStatus.Text = SaveSettings() ?? "Saved.";
    }

    private void OnResetKeys(object? sender, RoutedEventArgs e)
    {
        _settings.Keys = [];
        ApplyKeys();
        KeysStatus.Text = SaveSettings() ?? "Restored.";
    }

    private void OnTheme(object? sender, RoutedEventArgs e)
    {
        var light = LightBox.IsChecked == true;
        if (light == _settings.LightBoard) return;
        SetTheme(light);
        ApplyColors();
        ShowColors();
        if (SaveSettings() is { } error) Info.Text = error;
    }

    /// <summary>Changed colours belong to the theme they were made in, so they swap with it.</summary>
    private void SetTheme(bool light)
    {
        if (light == _settings.LightBoard) return;
        _settings.LightBoard = light;
        (_settings.Colors, _settings.OtherColors) = (_settings.OtherColors, _settings.Colors);
    }

    private void OnResetColors(object? sender, RoutedEventArgs e)
    {
        _settings.Colors = [];
        ApplyColors();
        ShowColors();
        if (SaveSettings() is { } error) Info.Text = error;
    }

    private void OnSaveKey(object? sender, RoutedEventArgs e)
    {
        var text = FzKeyBox.Text?.Trim() ?? "";
        if (text.Length > 0 && !FzReader.IsValidKey(FzReader.ParseKey(text)))
        {
            KeyStatus.Text = "That is not a valid FZ key. It was not saved.";
            return;
        }
        _settings.FzKey = text;
        KeyStatus.Text = SaveSettings() ?? "Saved.";
    }

    private void OnSaveCaeKey(object? sender, RoutedEventArgs e)
    {
        var text = CaeKeyBox.Text?.Trim() ?? "";
        if (text.Length > 0 && !FzReader.IsValidKey(FzReader.ParseKey(text), cae: true))
        {
            CaeKeyStatus.Text = "That is not a valid CAE key. It was not saved.";
            return;
        }
        _settings.CaeKey = text;
        CaeKeyStatus.Text = SaveSettings() ?? "Saved.";
    }

    private void OnSaveXzzKey(object? sender, RoutedEventArgs e)
    {
        var text = XzzKeyBox.Text?.Trim() ?? "";
        if (text.Length > 0 && !XzzReader.IsValidKey(XzzReader.ParseKey(text)))
        {
            XzzKeyStatus.Text = "That is not a valid XZZPCB key. It was not saved.";
            return;
        }
        _settings.XzzKey = text;
        XzzKeyStatus.Text = SaveSettings() ?? "Saved.";
    }

    private void OnSaveSumatra(object? sender, RoutedEventArgs e)
    {
        _settings.SumatraPath = SumatraBox.Text?.Trim() ?? "";
        SumatraStatus.Text = SaveSettings() ?? "Saved.";
    }

    private bool _showingOptions, _infoShown;

    private void ShowViewOptions()
    {
        _showingOptions = true;
        NotesBox.IsChecked = _settings.ShowNotes;
        NetWebBox.IsChecked = _settings.ShowNetWeb;
        PinsBox.IsChecked = _settings.ShowPins;
        PinNamesBox.IsChecked = _settings.ShowPinNames;
        PartNamesBox.IsChecked = _settings.ShowPartNames;
        HighlightNamesBox.IsChecked = _settings.HighlightPartNames;
        ImageBox.IsChecked = _settings.ShowImages;
        FillBoardBox.IsChecked = _settings.FillBoard;
        FillPartsBox.IsChecked = _settings.FillParts;
        InfoBox.IsChecked = _settings.ShowInfoPanel;
        PositionBox.IsChecked = _settings.ShowPosition;
        FpsBox.IsChecked = _settings.ShowFps;
        ZoomNetBox.IsChecked = _settings.ZoomOnNet;
        PdfWholeBox.IsChecked = _settings.PdfWholeWords;
        PdfCaseBox.IsChecked = _settings.PdfCaseSensitive;
        PartsNetBox.IsChecked = _settings.PartsOnNet;
        _showingOptions = false;
        ApplyViewOptions();
    }

    private void OnViewOption(object? sender, RoutedEventArgs e)
    {
        if (_showingOptions) return;
        _settings.ShowNotes = NotesBox.IsChecked == true;
        _settings.ShowNetWeb = NetWebBox.IsChecked == true;
        _settings.ShowPins = PinsBox.IsChecked == true;
        _settings.ShowPinNames = PinNamesBox.IsChecked == true;
        _settings.ShowPartNames = PartNamesBox.IsChecked == true;
        _settings.HighlightPartNames = HighlightNamesBox.IsChecked == true;
        _settings.ShowImages = ImageBox.IsChecked == true;
        _settings.FillBoard = FillBoardBox.IsChecked == true;
        _settings.FillParts = FillPartsBox.IsChecked == true;
        _settings.ShowInfoPanel = InfoBox.IsChecked == true;
        _settings.ShowPosition = PositionBox.IsChecked == true;
        _settings.ShowFps = FpsBox.IsChecked == true;
        _settings.ZoomOnNet = ZoomNetBox.IsChecked == true;
        _settings.PartsOnNet = PartsNetBox.IsChecked == true;
        _settings.PdfWholeWords = PdfWholeBox.IsChecked == true;
        _settings.PdfCaseSensitive = PdfCaseBox.IsChecked == true;
        ApplyViewOptions();
        if (SaveSettings() is { } error) Info.Text = error;
    }

    private void ApplyViewOptions()
    {
        View.ShowNotes = _settings.ShowNotes;
        View.ShowNetWeb = _settings.ShowNetWeb;
        View.ShowPins = _settings.ShowPins;
        View.ShowPinNames = _settings.ShowPinNames;
        View.ShowPartNames = _settings.ShowPartNames;
        View.HighlightPartNames = _settings.HighlightPartNames;
        View.ShowImages = _settings.ShowImages;
        View.FillBoard = _settings.FillBoard;
        View.FillParts = _settings.FillParts;
        View.ZoomOnNet = _settings.ZoomOnNet;
        View.PartsOnNet = _settings.PartsOnNet;
        ShowInfoPanel(_settings.ShowInfoPanel);
        View.ShowCodeOnBoard = !_settings.ShowInfoPanel;
        CountFrames(_settings.ShowFps);
        ShowReadout();
    }

    private void ShowInfoPanel(bool show)
    {
        var column = BoardArea.ColumnDefinitions[2];
        // Keep the width the user dragged it to, but not the one the window starts with.
        if (_infoShown && InfoPanel.IsVisible && column.Width.Value > 0) _settings.InfoPanelWidth = column.Width.Value;
        // Narrower than this and its texts break up into single letters.
        column.MinWidth = show ? InfoMinimum : 0;
        column.Width = new GridLength(show ? Math.Clamp(_settings.InfoPanelWidth, InfoMinimum, 900) : 0);
        BoardArea.ColumnDefinitions[0].MinWidth = 200;
        BoardArea.ColumnDefinitions[1].Width = new GridLength(show ? 8 : 0);
        InfoPanel.IsVisible = InfoSplitter.IsVisible = show;
        ShowCounts();
        _infoShown = true;
        FitInfoPanel();
        if (show) ShowInfo();
    }

    private double InfoMinimum => 270 * Math.Max(1, FontSize / 14);

    /// <summary>A smaller window takes room from the panel, down to its minimum, before cutting it off.</summary>
    private void FitInfoPanel()
    {
        if (!InfoPanel.IsVisible || BoardArea.Bounds.Width <= 0) return;
        var column = BoardArea.ColumnDefinitions[2];
        var room = Math.Max(InfoMinimum, BoardArea.Bounds.Width - 208);
        if (column.Width.Value > room) column.Width = new GridLength(room);
    }

    private void OnToggleSidebar(object? sender, RoutedEventArgs e)
    {
        _settings.SidebarCollapsed = !_settings.SidebarCollapsed;
        SetSidebar(_settings.SidebarCollapsed);
        if (SaveSettings() is { } error) Info.Text = error;
    }

    private void SetSidebar(bool collapsed)
    {
        Classes.Set("collapsed", collapsed);
        Root.ColumnDefinitions[0].Width = new GridLength(collapsed ? 56 : 180);
        // The gap seen beside the menu matches the 24 on the right. The menu's own padding makes up the rest:
        // 20 around the icons when collapsed, 4 beside the entries when expanded.
        Pages.Margin = new Avalonia.Thickness(collapsed ? 4 : 20, 16, 24, 16);
    }

    /// <returns>Null, or why the settings could not be saved.</returns>
    private string? SaveSettings()
    {
        try
        {
            _settings.Save();
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"Could not save: {ex.Message}";
        }
    }

    private async void OnImport(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose the original's obv.conf",
            FileTypeFilter = [new FilePickerFileType("Configuration") { Patterns = ["*.conf"] }, FilePickerFileTypes.All],
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return;
        try
        {
            var taken = Import(ObvConfig.Read(path));
            ShowSettings();
            ImportStatus.Text = SaveSettings() ?? (taken.Count == 0
                ? "Nothing to import was found."
                : "Imported: " + string.Join(", ", taken) + ".");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ImportStatus.Text = $"Could not read it: {ex.Message}";
        }
    }

    /// <returns>What was taken over.</returns>
    private List<string> Import(Dictionary<string, string> values)
    {
        var taken = new List<string>();
        string Value(string name) => values.GetValueOrDefault(name, "");

        if (FzReader.IsValidKey(FzReader.ParseKey(Value("FZKey"))))
        {
            _settings.FzKey = Value("FZKey");
            taken.Add("FZ key");
        }
        if (FzReader.IsValidKey(FzReader.ParseKey(Value("CAEKey")), cae: true))
        {
            _settings.CaeKey = Value("CAEKey");
            taken.Add("CAE key");
        }
        if (XzzReader.IsValidKey(XzzReader.ParseKey(Value("XZZPCBKey"))))
        {
            _settings.XzzKey = Value("XZZPCBKey");
            taken.Add("XZZPCB key");
        }

        if (Value("colorTheme") is { Length: > 0 } theme) SetTheme(theme != "dark");
        var colors = BoardColors.Names
            .Where(name => BoardColors.TryParse(Value(name), out _))
            .ToDictionary(name => name, Value);
        if (colors.Count > 0)
        {
            _settings.Colors = colors;
            taken.Add("colours");
        }

        var shortcuts = 0;
        foreach (var (action, _, _) in KeyMap.Defaults)
        {
            if (Value("KeyBinding" + action) is not { Length: > 0 } binding) continue;
            _settings.Keys[action] = KeyMap.FromObv(binding);
            shortcuts++;
        }
        if (shortcuts > 0) taken.Add("shortcuts");

        var views = 0;
        void Flag(string name, Action<bool> set)
        {
            if (Value(name) is not ("true" or "false")) return;
            set(Value(name) == "true");
            views++;
        }
        Flag("showPosition", v => _settings.ShowPosition = v);
        Flag("showFPS", v => _settings.ShowFps = v);
        Flag("showAnnotations", v => _settings.ShowNotes = v);
        Flag("showNetWeb", v => _settings.ShowNetWeb = v);
        Flag("showPins", v => _settings.ShowPins = v);
        Flag("showPinName", v => _settings.ShowPinNames = v);
        Flag("showPartName", v => _settings.ShowPartNames = v);
        Flag("showBackgroundImage", v => _settings.ShowImages = v);
        Flag("boardFill", v => _settings.FillBoard = v);
        Flag("fillParts", v => _settings.FillParts = v);
        Flag("showInfoPanel", v => _settings.ShowInfoPanel = v);
        Flag("infoPanelCenterZoomNets", v => _settings.ZoomOnNet = v);
        Flag("infoPanelSelectPartsOnNet", v => _settings.PartsOnNet = v);
        if (views > 0) taken.Add("view options");

        var sizes = false;
        if (int.TryParse(Value("dpi"), out var dpi))
        {
            _settings.Scale = Math.Clamp(dpi, 50, 300);
            sizes = true;
        }
        // The original's usual font size is 20, which looks like 14 here.
        if (double.TryParse(Value("fontSize"), NumberStyles.Float, CultureInfo.InvariantCulture, out var font))
        {
            _settings.FontSize = (int)Math.Clamp(Math.Round(font * 0.7), 10, 24);
            sizes = true;
        }
        if (sizes) taken.Add("sizes");

        if (_settings.Tuning.Import(values) > 0) taken.Add("behaviour");
        if (int.TryParse(Value("windowX"), out var width) && int.TryParse(Value("windowY"), out var height) &&
            width >= MinWidth && height >= MinHeight)
        {
            (Width, Height) = (width, height);
            taken.Add("window size");
        }

        if (Value("pdfSoftwarePath") is { Length: > 0 } sumatra)
        {
            _settings.SumatraPath = sumatra;
            taken.Add("SumatraPDF path");
        }
        return taken;
    }
}
