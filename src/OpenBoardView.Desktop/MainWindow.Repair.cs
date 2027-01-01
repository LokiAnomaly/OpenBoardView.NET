using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

/// <summary>Reference readings per net and check marks on parts.</summary>
public partial class MainWindow
{
    private RepairData _repair = new();
    /// <summary>The board the data belongs to; null when it must not be saved.</summary>
    private string? _repairBoard;
    private bool _repairChanged;

    private void LoadRepair(string path)
    {
        SaveRepair();
        (_repair, _repairBoard, _repairChanged) = (new(), null, false);
        try
        {
            _repair = RepairData.Load(path);
            _repairBoard = path;
        }
        catch (Exception e) // damaged or not allowed
        {
            Info.Text = e.Message;
        }
        ShowMarks();
    }

    /// <summary>Outlines on the board go with the check marks switch.</summary>
    private void ShowMarks() =>
        View.Marks = _settings.PanelMarks ? _repair.Marks : new Dictionary<string, PartMark>();

    private bool _fillingRepairOptions;

    private void OnRepairOption(object? sender, RoutedEventArgs e)
    {
        if (_fillingRepairOptions) return;
        var (readings, marks) = (ReadingsBox.IsChecked == true, MarksBox.IsChecked == true);
        if (readings == _settings.PanelReadings && marks == _settings.PanelMarks) return;
        (_settings.PanelReadings, _settings.PanelMarks) = (readings, marks);
        if (SaveSettings() is { } error) Info.Text = error;
        ShowMarks();
        ShowInfo();
    }

    /// <summary>Fills in the switches, and adds those for the lists to the settings page.</summary>
    private void ShowRepairOptions()
    {
        _fillingRepairOptions = true;
        (ReadingsBox.IsChecked, MarksBox.IsChecked) = (_settings.PanelReadings, _settings.PanelMarks);
        _fillingRepairOptions = false;

        void Add(string text, bool on, Action<bool> set)
        {
            var box = new CheckBox { Content = text, IsChecked = on };
            box.IsCheckedChanged += (_, _) =>
            {
                set(box.IsChecked == true);
                if (SaveSettings() is { } error) Info.Text = error;
                FillParts();
                FillNets();
            };
            BehaviourPanel.Children.Add(box);
        }
        Heading("Parts and nets tabs");
        Add("Show reference readings in the net list", _settings.ListReadings, on => _settings.ListReadings = on);
        Add("Show check marks in the part list", _settings.ListMarks, on => _settings.ListMarks = on);
    }

    private string MarkText(string part) =>
        _settings.ListMarks && _repair.Mark(part) is var mark && mark != PartMark.None ? $"    [{mark}]" : "";

    private string ReadingText(string net)
    {
        if (!_settings.ListReadings) return "";
        var r = _repair.Reading(net);
        return (r.Diode.Length > 0 ? $"    Diode: {r.Diode}" : "") +
               (r.Voltage.Length > 0 ? $"    Voltage: {r.Voltage}" : "") +
               (r.Resistance.Length > 0 ? $"    Resistance: {r.Resistance}" : "");
    }

    private void SaveRepair()
    {
        if (!_repairChanged || _repairBoard is null) return;
        FillParts();
        FillNets();
        try
        {
            _repair.Save(_repairBoard);
            _repairChanged = false;
        }
        catch (Exception e) // such as a read-only folder
        {
            Info.Text = $"Could not save readings and marks: {e.Message}";
        }
    }

    private StackPanel ReadingBoxes(string net)
    {
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(new TextBlock { Text = "Reference readings", FontSize = 12 });
        void Add(string label, string value, Func<NetReading, string, NetReading> change)
        {
            var box = new TextBox { Text = value, PlaceholderText = label, IsEnabled = _repairBoard is not null };
            ToolTip.SetTip(box, label);
            // Kept as it is typed, because the panel can be rebuilt before the box loses focus.
            box.TextChanged += (_, _) =>
            {
                var before = _repair.Reading(net);
                var after = change(before, box.Text?.Trim() ?? "");
                if (after == before) return;
                _repair.SetReading(net, after);
                _repairChanged = true;
            };
            box.LostFocus += (_, _) => SaveRepair();
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) SaveRepair(); };
            stack.Children.Add(box);
        }
        var now = _repair.Reading(net);
        Add("Diode mode", now.Diode, (r, v) => r with { Diode = v });
        Add("Voltage", now.Voltage, (r, v) => r with { Voltage = v });
        Add("Resistance", now.Resistance, (r, v) => r with { Resistance = v });
        return stack;
    }

    private ComboBox MarkBox(string part)
    {
        var box = new ComboBox
        {
            ItemsSource = new[] { "Not marked", "Checked (green)", "Suspect (orange)", "Replaced (blue)" },
            SelectedIndex = (int)_repair.Mark(part),
            IsEnabled = _repairBoard is not null,
        };
        box.SelectionChanged += (_, _) =>
        {
            _repair.SetMark(part, (PartMark)box.SelectedIndex);
            _repairChanged = true;
            SaveRepair();
            ShowMarks();
        };
        return box;
    }

    private void OnBack(object? sender, RoutedEventArgs e) => View.Back();
    private void OnForward(object? sender, RoutedEventArgs e) => View.Forward();
}
