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

    /// <summary>The kind of reading whose box takes the keyboard when the panel is next filled.</summary>
    private string? _focusReading;

    private void GoToUnmeasured(string net, string kind, Func<NetReading, string> value)
    {
        if (View.Board is not { } board) return;
        // Ground is what one measures against.
        var nets = board.NetList().Select(n => n.Key)
            .Where(n => Board.IsConnected(n) && n is not ("GND" or "GROUND")).ToList();
        if (_repair.NextUnmeasured(nets, net, value) is not { } next)
        {
            Info.Text = $"Every net has a value for {kind.ToLowerInvariant()}.";
            return;
        }
        _focusReading = kind;
        View.FindNet(next);
        _focusReading = null;
    }

    private StackPanel ReadingBoxes(string net)
    {
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(new TextBlock { Text = "Readings: reference | now", FontSize = 12 });
        void Add(string label, Func<NetReading, string> get, Func<NetReading, string, NetReading> change)
        {
            var box = new TextBox { Text = get(_repair.Reading(net)), PlaceholderText = label, IsEnabled = _repairBoard is not null };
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
            box.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                SaveRepair();
                // Posted, because going to the next net rebuilds the panel this box is in.
                Avalonia.Threading.Dispatcher.UIThread.Post(() => GoToUnmeasured(net, label, get));
            };
            if (_focusReading == label)
            {
                _focusReading = null;
                box.AttachedToVisualTree += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => box.Focus());
            }
            var now = new TextBox { Text = get(_repair.Now(net)), PlaceholderText = "Now", IsEnabled = _repairBoard is not null };
            ToolTip.SetTip(now, $"{label}: what your meter shows now");
            var warning = new TextBlock { Text = $"{label} differs from the reference", FontSize = 12, Foreground = Avalonia.Media.Brushes.OrangeRed };
            void Check() => warning.IsVisible = RepairData.Differs(box.Text?.Trim() ?? "", now.Text?.Trim() ?? "");
            box.TextChanged += (_, _) => Check();
            now.TextChanged += (_, _) =>
            {
                var before = _repair.Now(net);
                var after = change(before, now.Text?.Trim() ?? "");
                if (after != before)
                {
                    _repair.SetNow(net, after);
                    _repairChanged = true;
                }
                Check();
            };
            now.LostFocus += (_, _) => SaveRepair();
            now.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; SaveRepair(); } };
            Check();
            Grid.SetColumn(now, 1);
            stack.Children.Add(new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 4, Children = { box, now } });
            stack.Children.Add(warning);
        }
        Add("Diode mode", r => r.Diode, (r, v) => r with { Diode = v });
        Add("Voltage", r => r.Voltage, (r, v) => r with { Voltage = v });
        Add("Resistance", r => r.Resistance, (r, v) => r with { Resistance = v });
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
