using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

/// <summary>Sizes, the colour editor and the readout under the board.</summary>
public partial class MainWindow
{
    private bool _showingSizes, _showingColors;
    private readonly Dictionary<string, (ColorPicker Picker, TextBox Hex)> _colorRows = [];
    private DispatcherTimer? _saveSoon;

    private void ShowSizes()
    {
        _showingSizes = true;
        // An imported value need not be one of the usual steps.
        ScaleBox.ItemsSource = new[] { 75, 90, 100, 110, 125, 150, 175, 200, 250, _settings.Scale }
            .Distinct().Order().ToList();
        ScaleBox.SelectedItem = _settings.Scale;
        FontSizeBox.ItemsSource = new[] { 10, 11, 12, 13, 14, 15, 16, 18, 20, 22, 24, _settings.FontSize }
            .Distinct().Order().ToList();
        FontSizeBox.SelectedItem = _settings.FontSize;
        _showingSizes = false;
        ApplySizes();
    }

    private void OnSizes(object? sender, SelectionChangedEventArgs e)
    {
        if (_showingSizes || ScaleBox.SelectedItem is not int scale || FontSizeBox.SelectedItem is not int font) return;
        (_settings.Scale, _settings.FontSize) = (scale, font);
        ApplySizes();
        ShowInfoPanel(_settings.ShowInfoPanel); // its least width goes with the font
        if (SaveSettings() is { } error) Info.Text = error;
    }

    private void ApplySizes()
    {
        var scale = Math.Clamp(_settings.Scale, 50, 300) / 100.0;
        Scaler.LayoutTransform = new ScaleTransform(scale, scale);
        double font = Math.Clamp(_settings.FontSize, 10, 24);
        FontSize = font;
        var resources = Application.Current!.Resources;
        resources["ControlContentThemeFontSize"] = font;
        resources["NoteFontSize"] = font - 2;
        resources["TitleFontSize"] = font * 2;
        resources["GlyphFontSize"] = font + 2;
        View.TextSize = font;
    }

    private void BuildColorRows()
    {
        foreach (var name in BoardColors.Editable)
        {
            var label = new TextBlock { Text = BoardColors.Label(name), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            var picker = new ColorPicker { IsAlphaEnabled = true, Margin = new Thickness(0, 0, 8, 0) };
            var hex = new TextBox { Margin = new Thickness(0, 0, 8, 0) };
            var reset = new Button { Content = "Reset" };
            picker.ColorChanged += (_, e) =>
            {
                if (_showingColors) return;
                var c = e.NewColor;
                SetColor(name, (uint)(c.R << 24 | c.G << 16 | c.B << 8 | c.A));
            };
            hex.LostFocus += (_, _) => TakeHex(name);
            hex.KeyDown += (_, e) => { if (e.Key == Key.Enter) TakeHex(name); };
            reset.Click += (_, _) =>
            {
                SetColor(name, BoardColors.For(_settings.LightBoard)[name]);
                ShowColor(name);
            };

            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("240,Auto,140,Auto") };
            Control[] cells = [label, picker, hex, reset];
            for (var i = 0; i < cells.Length; i++)
            {
                Grid.SetColumn(cells[i], i);
                row.Children.Add(cells[i]);
            }
            ColorsPanel.Children.Add(row);
            _colorRows[name] = (picker, hex);
        }
    }

    private void ShowColors()
    {
        foreach (var name in _colorRows.Keys) ShowColor(name);
    }

    private void ShowColor(string name)
    {
        var rgba = BoardColors.For(_settings.LightBoard, _settings.Colors)[name];
        var (picker, hex) = _colorRows[name];
        _showingColors = true;
        picker.Color = Color.FromArgb((byte)rgba, (byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8));
        hex.Text = BoardColors.Format(rgba);
        _showingColors = false;
    }

    /// <summary>A colour typed as 0xRRGGBBAA, as in obv.conf.</summary>
    private void TakeHex(string name)
    {
        var text = _colorRows[name].Hex.Text?.Trim() ?? "";
        var digits = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text.Length - 2 : text.Length;
        if (digits == 8 && BoardColors.TryParse(text, out var rgba)) SetColor(name, rgba);
        ShowColor(name); // puts back the colour in use if the text was not one
    }

    private void SetColor(string name, uint rgba)
    {
        if (BoardColors.For(_settings.LightBoard, _settings.Colors)[name] == rgba) return;
        if (BoardColors.For(_settings.LightBoard)[name] == rgba) _settings.Colors.Remove(name);
        else _settings.Colors[name] = BoardColors.Format(rgba);
        _colorRows[name].Hex.Text = BoardColors.Format(rgba);
        ApplyColors();
        SaveSoon();
    }

    /// <summary>Dragging in a picker changes the colour many times a second; write the file once it rests.</summary>
    private void SaveSoon()
    {
        if (_saveSoon is null)
        {
            _saveSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _saveSoon.Tick += (_, _) =>
            {
                _saveSoon.Stop();
                if (SaveSettings() is { } error) Info.Text = error;
            };
        }
        _saveSoon.Stop();
        _saveSoon.Start();
    }

    private (double X, double Y)? _cursor;
    private string _frameRate = "";
    private int _frameLoop, _frames;
    private bool _countingFrames;
    private TimeSpan? _countingSince;

    private void OnCursorMoved((double X, double Y)? position)
    {
        _cursor = position;
        ShowReadout();
    }

    private void ShowReadout()
    {
        var position = _settings.ShowPosition && _cursor is (var x, var y) ? Readout.Position(x, y) : "";
        FpsText.IsVisible = _settings.ShowFps;
        // Something to click before the first count is in.
        FpsText.Text = _frameRate.Length > 0 ? _frameRate : "FPS: …";
        ReadoutText.Text = position;
    }

    /// <summary>Counts the frames the window manages, which drop when drawing the board takes long.</summary>
    private void CountFrames(bool count)
    {
        if (count == _countingFrames) return;
        _countingFrames = count;
        _frameLoop++; // ends a loop that is still waiting for its frame
        _frames = 0;
        _countingSince = null;
        _frameRate = "";
        if (!count) _graphs?.Close();
        if (count) NextFrame(_frameLoop);
    }

    private FrameGraphWindow? _graphs;

    private void OnFpsTapped(object? sender, TappedEventArgs e)
    {
        if (_graphs is not null)
        {
            _graphs.Close();
            return;
        }
        _graphs = new FrameGraphWindow(View);
        _graphs.Closed += (_, _) => _graphs = null;
        _graphs.Show(this); // stays above the board, and closes with it
    }

    private void NextFrame(int loop) => RequestAnimationFrame(now =>
    {
        if (loop != _frameLoop) return;
        _countingSince ??= now;
        var seconds = (now - _countingSince.Value).TotalSeconds;
        if (seconds >= 0.5)
        {
            _frameRate = $"FPS: {_frames / seconds:0}";
            (_frames, _countingSince) = (0, now);
            ShowReadout();
        }
        _frames++;
        NextFrame(loop);
    });
}
