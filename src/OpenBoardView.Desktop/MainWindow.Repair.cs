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
        View.Marks = _repair.Marks;
    }

    private void SaveRepair()
    {
        if (!_repairChanged || _repairBoard is null) return;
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
            View.Marks = _repair.Marks;
        };
        return box;
    }

    private void OnBack(object? sender, RoutedEventArgs e) => View.Back();
    private void OnForward(object? sender, RoutedEventArgs e) => View.Forward();
}
