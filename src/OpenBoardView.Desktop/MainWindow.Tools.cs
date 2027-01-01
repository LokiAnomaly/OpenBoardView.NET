using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

/// <summary>Sharing readings, the repair report and comparing two boards.</summary>
public partial class MainWindow
{
    private void OnTools(object? sender, RoutedEventArgs e)
    {
        MenuItem Item(string text, Action? click)
        {
            var item = new MenuItem { Header = new TextBlock { Text = text } };
            if (click is not null) item.Click += (_, _) => click();
            return item;
        }
        var compare = Item("Compare with older revision", null);
        foreach (var other in _tabs.Where(t => t != _tab))
            compare.Items.Add(Item(Path.GetFileName(other.Path), () => Compare(other)));
        compare.IsEnabled = compare.Items.Count > 0;

        var menu = new MenuFlyout
        {
            Items =
            {
                Item("Export readings…", ExportReadings),
                Item("Import readings…", ImportReadings),
                Item("Repair report…", SaveReport),
                compare,
            },
        };
        menu.ShowAt(ToolsButton);
    }

    private async Task<bool> SaveText(string title, string name, string extension, Func<string> text)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = name,
            DefaultExtension = extension,
        });
        if (file is null) return false;
        var bytes = Encoding.UTF8.GetBytes(text());
        await using var stream = await file.OpenWriteAsync();
        await stream.WriteAsync(bytes);
        Info.Text = $"Saved {file.Name}.";
        return true;
    }

    private async void ExportReadings()
    {
        if (_tab is not { } tab) return;
        var data = _repair;
        if (data.Readings.Count == 0) { Info.Text = "There are no readings to export."; return; }
        try
        {
            await SaveText("Export readings", Path.GetFileNameWithoutExtension(tab.Path) + ".readings.json", "json",
                data.ExportReadings);
        }
        catch (Exception ex) { Info.Text = $"Could not export: {ex.Message}"; }
    }

    private async void ImportReadings()
    {
        if (_tab is not { } tab) return;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Import readings" });
            // The tab may have changed while the picker was open.
            if (files.Count == 0 || tab != _tab || _repairBoard is null) return;
            await using var stream = await files[0].OpenReadAsync();
            using var reader = new StreamReader(stream);
            var other = RepairData.Parse(await reader.ReadToEndAsync());
            if (tab != _tab) return;
            var (added, kept, unknown) = _repair.Import(other, net => tab.Board.Nets.Contains(net));
            _repairChanged = true;
            SaveRepair();
            ShowInfo();
            Info.Text = $"Imported {added} values. Kept {kept} of yours that differ. {unknown} nets are not on this board.";
        }
        catch (Exception ex) { Info.Text = $"Could not import: {ex.Message}"; }
    }

    private async void SaveReport()
    {
        if (_tab is not { } tab) return;
        try
        {
            // Taken before the picker, so that the report is of the board shown now.
            var name = Path.GetFileName(tab.Path);
            var html = RepairReport.Html(name, DateTime.Now, ViewPng(), _repair, View.Notes);
            await SaveText("Save repair report", Path.GetFileNameWithoutExtension(name) + "-report.html", "html", () => html);
        }
        catch (Exception ex) { Info.Text = $"Could not save the report: {ex.Message}"; }
    }

    private void Compare(BoardTab older)
    {
        if (_tab is not { } newer) return;
        var diff = BoardDiff.Between(older.Board, newer.Board);
        newer.Comparison = new(diff, Path.GetFileName(older.Path), true);
        older.Comparison = new(diff, Path.GetFileName(newer.Path), false);
        View.Differences = diff.Outlines(true);
        ShowInfoPanel(true);
        InfoBox.IsChecked = true;
        ShowInfo();
    }

    private sealed record Comparison(BoardDiff Diff, string Other, bool IsNewer);

    private StackPanel ComparisonPanel(Comparison comparison)
    {
        var (diff, other, isNewer) = comparison;
        var stack = new StackPanel { Spacing = 4 };
        void List(string title, IReadOnlyList<string> names, Action<string>? show)
        {
            stack.Children.Add(new TextBlock { Text = $"{title}: {names.Count}", FontSize = 12 });
            if (names.Count == 0) return;
            var list = new ListBox { ItemsSource = names, MaxHeight = FontSize * 10, FontSize = 12 };
            list.SelectionChanged += (_, _) =>
            {
                // Posted, because showing the name rebuilds this list.
                if (show is not null && list.SelectedItem is string name)
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => show(name));
            };
            stack.Children.Add(list);
        }
        // Added things exist on the newer board only, and removed ones on the older.
        Action<string> part = n => View.FindPart(n), net = n => View.FindNet(n);
        List("Added parts (green)", diff.AddedParts, isNewer ? part : null);
        List("Removed parts (red)", diff.RemovedParts, isNewer ? null : part);
        List("Reconnected parts (yellow)", diff.ReconnectedParts, part);
        List("Added nets", diff.AddedNets, isNewer ? net : null);
        List("Removed nets", diff.RemovedNets, isNewer ? null : net);
        var changes = new Expander
        {
            Header = $"{(isNewer ? "Changes since" : "Changed in")} {other}",
            Content = stack,
            IsExpanded = true,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
        };
        // Above the lists, so that it is in reach without scrolling, also when they are folded away.
        var close = new Button
        {
            Content = "✕ Close comparison",
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
        };
        close.Click += (_, _) => CloseComparison(comparison);
        return new StackPanel { Spacing = 4, Children = { close, changes } };
    }

    /// <summary>Takes the outlines and the change lists off both boards of a comparison.</summary>
    private void CloseComparison(Comparison comparison)
    {
        foreach (var tab in _tabs)
            if (ReferenceEquals(tab.Comparison?.Diff, comparison.Diff)) tab.Comparison = null;
        View.Differences = new Dictionary<string, DiffKind>();
        // Posted, because showing the panel again removes the button that was clicked.
        Avalonia.Threading.Dispatcher.UIThread.Post(ShowInfo);
    }
}
