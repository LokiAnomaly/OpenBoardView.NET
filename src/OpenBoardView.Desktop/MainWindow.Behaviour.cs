using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

/// <summary>The behaviour settings: the original's program and board appearance preferences.</summary>
public partial class MainWindow
{
    private FontFamily _usualFont = null!;

    private void ShowBehaviour()
    {
        var t = _settings.Tuning;
        BehaviourPanel.Children.Clear();
        Heading("Zoom and pan");
        Number("Zoom per wheel notch or key, %", t.ZoomStep, 1, 200, 1, v => t.ZoomStep = v);
        Number("Ctrl makes zooming finer by", t.ZoomModifier, 1, 50, 1, v => t.ZoomModifier = (int)v);
        Number("Pan per key, pixels", t.PanStep, 1, 1000, 5, v => t.PanStep = (int)v);
        Number("Ctrl makes panning finer by", t.PanModifier, 1, 50, 1, v => t.PanModifier = (int)v);
        Number("Room around a selection (1 = none)", t.PartZoomOut, 1.1, 20, 0.1, v => t.PartZoomOut = v);
        Check("Bring search results into view", t.CenterSearchResults, v => t.CenterSearchResults = v);
        Check("Change sides upside down, as the original does", t.ChangeSideUpsideDown, v => t.ChangeSideUpsideDown = v);
        Check("Change sides around the pointer (Shift does the opposite)", t.FlipAroundPointer, v => t.FlipAroundPointer = v);

        Heading("Pins and lines");
        Number("Mark pin 1 on parts with at least this many pins", t.Pin1Threshold, 1, 1000, 1, v => t.Pin1Threshold = (int)v);
        Check("Square pins", t.SquarePins, v => t.SquarePins = v);
        Number("Hide pins smaller than, pixels", t.MinimumPinSize, 0, 50, 0.5, v => t.MinimumPinSize = v);
        Number("Halo width", t.HaloThickness, 0.5, 20, 0.5, v => t.HaloThickness = v);
        Number("Net web width", t.NetWebThickness, 0.5, 20, 0.5, v => t.NetWebThickness = v);
        Number("Note flag size", t.NoteFlagSize, 4, 100, 1, v => t.NoteFlagSize = (int)v);
        Number("Note flag distance", t.NoteFlagOffset, 0, 100, 1, v => t.NoteFlagOffset = (int)v);
        Number("Board fill line spacing", t.FillSpacing, 1, 50, 1, v => t.FillSpacing = (int)v);

        Heading("Other");
        Check("Slow CPU: no smoothing, no fills, square pins", t.SlowCpu, v => t.SlowCpu = v);
        var font = new TextBox { Text = t.FontName, PlaceholderText = "Name of an installed font", Width = 240 };
        font.LostFocus += (_, _) =>
        {
            var name = font.Text?.Trim() ?? "";
            if (name == t.FontName) return;
            t.FontName = name;
            TuningChanged();
            if (name.Length > 0 && FontFinder.Find(name) is null) Info.Text = $"No font named {name} is installed.";
        };
        Row("Font", font);
        ShowRepairOptions();
        Heading("Startup");
        var reopen = new CheckBox { Content = "Reopen tabs on startup", IsChecked = _settings.ReopenTabs };
        reopen.IsCheckedChanged += (_, _) =>
        {
            _settings.ReopenTabs = reopen.IsChecked == true;
            KeepTabs();
            if (SaveSettings() is { } error) Info.Text = error;
        };
        BehaviourPanel.Children.Add(reopen);
        ApplyBehaviour();
    }

    private void Heading(string text) => BehaviourPanel.Children.Add(new TextBlock
    {
        Text = text,
        FontWeight = FontWeight.SemiBold,
        Margin = new Avalonia.Thickness(0, 8, 0, 0),
    });

    private void Row(string label, Control control)
    {
        var name = new TextBlock
        {
            Text = label,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("320,Auto") };
        Grid.SetColumn(control, 1);
        row.Children.Add(name);
        row.Children.Add(control);
        BehaviourPanel.Children.Add(row);
    }

    private void Number(string label, double value, double low, double high, double step, Action<double> set)
    {
        var box = new NumericUpDown
        {
            Minimum = (decimal)low,
            Maximum = (decimal)high,
            Increment = (decimal)step,
            Value = (decimal)Math.Clamp(value, low, high),
            Width = 150,
        };
        box.ValueChanged += (_, _) =>
        {
            if (box.Value is not { } changed) return;
            set((double)changed);
            TuningChanged();
        };
        Row(label, box);
    }

    private void Check(string label, bool value, Action<bool> set)
    {
        var box = new CheckBox { Content = label, IsChecked = value };
        box.IsCheckedChanged += (_, _) =>
        {
            set(box.IsChecked == true);
            TuningChanged();
        };
        BehaviourPanel.Children.Add(box);
    }

    private void TuningChanged()
    {
        ApplyBehaviour();
        SaveSoon();
    }

    private void ApplyBehaviour()
    {
        _settings.Tuning.Clamp();
        View.Tuning = _settings.Tuning;
        FontFamily = FontFinder.Find(_settings.Tuning.FontName) ?? _usualFont;
    }

    private void OnResetBehaviour(object? sender, RoutedEventArgs e)
    {
        _settings.Tuning = new Tuning();
        ShowBehaviour();
        if (SaveSettings() is { } error) Info.Text = error;
    }
}
