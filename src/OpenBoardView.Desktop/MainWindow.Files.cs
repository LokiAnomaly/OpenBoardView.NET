using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

/// <summary>Background pictures and the PDF of the open board.</summary>
public partial class MainWindow
{
    private void LoadBoardFiles(string path)
    {
        _config = null;
        try
        {
            _config = BoardConfig.Load(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Info.Text = $"Could not read the board's .conf: {ex.Message}";
        }
        LoadPictures();
        BuildFilesPage();
        ListenForPdf();
        if (_config is { RefusedPaths.Count: > 0 })
            Info.Text = "Not opened, because the board's .conf points to another computer: " +
                        string.Join(", ", _config.RefusedPaths);
    }

    private void LoadPictures()
    {
        // Let the view go of the old pictures before they are disposed.
        View.SetImages(new BackgroundImage(), null, new BackgroundImage(), null);
        _topPicture?.Dispose();
        _bottomPicture?.Dispose();
        _topPicture = LoadPicture(_config?.Top.File);
        _bottomPicture = LoadPicture(_config?.Bottom.File);
        if (_config is not null) View.SetImages(_config.Top, _topPicture, _config.Bottom, _bottomPicture);
    }

    private Bitmap? LoadPicture(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        try
        {
            return new Bitmap(path);
        }
        catch (Exception ex) // missing, or not a picture
        {
            Info.Text = $"Could not load {Path.GetFileName(path)}: {ex.Message}";
            return null;
        }
    }

    private void BuildFilesPage()
    {
        FilesPanel.Children.Clear();
        FilesNote.Text = _config is null
            ? "Open a board file first."
            : "Saved in a .conf file next to the board, as the original does.";
        if (_config is null) return;

        FilesPanel.Children.Add(PictureCard("Top picture", _config.Top));
        FilesPanel.Children.Add(PictureCard("Bottom picture", _config.Bottom));

        var pdf = new TextBlock { Text = _config.PdfPath, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var choose = new Button { Content = "Choose PDF…" };
        choose.Click += async (_, _) =>
        {
            if (await Pick("Choose the board's PDF", "PDF", ["*.pdf"]) is not { } file || _config is null) return;
            _config.PdfPath = file;
            SaveConfig();
            ListenForPdf();
            BuildFilesPage();
        };
        FilesPanel.Children.Add(Card("PDF", pdf, choose));
    }

    private static Border Card(string title, params Control[] content)
    {
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(new TextBlock { Text = title, FontWeight = Avalonia.Media.FontWeight.SemiBold });
        stack.Children.AddRange(content);
        var card = new Border { Child = stack };
        card.Classes.Add("card");
        return card;
    }

    private Border PictureCard(string title, BackgroundImage image)
    {
        var name = new TextBlock
        {
            Text = image.File.Length == 0 ? "None" : image.File,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        };
        var choose = new Button { Content = "Choose…" };
        choose.Click += async (_, _) =>
        {
            if (await Pick("Choose a picture", "Pictures", ["*.png", "*.jpg", "*.jpeg", "*.bmp"]) is not { } file) return;
            image.File = file;
            Changed();
        };
        var remove = new Button { Content = "Remove", IsEnabled = image.File.Length > 0 };
        remove.Click += (_, _) =>
        {
            image.File = "";
            Changed();
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.AddRange([choose, remove]);

        var numbers = new WrapPanel();
        numbers.Children.AddRange(
        [
            Number("Left", image.OffsetX, 10, v => image.OffsetX = (int)v),
            Number("Bottom", image.OffsetY, 10, v => image.OffsetY = (int)v),
            Number("Width scale", image.ScalingX, 0.01, v => image.ScalingX = v),
            Number("Height scale", image.ScalingY, 0.01, v => image.ScalingY = v),
            Number("Transparency", image.Transparency, 0.05, v => image.Transparency = Math.Clamp(v, 0, 1)),
        ]);
        var mirrorX = new CheckBox { Content = "Mirror left to right", IsChecked = image.MirrorX };
        var mirrorY = new CheckBox { Content = "Mirror top to bottom", IsChecked = image.MirrorY };
        mirrorX.IsCheckedChanged += (_, _) => { image.MirrorX = mirrorX.IsChecked == true; Moved(); };
        mirrorY.IsCheckedChanged += (_, _) => { image.MirrorY = mirrorY.IsChecked == true; Moved(); };

        return Card(title, name, buttons, numbers, mirrorX, mirrorY);

        // Another file: load it and show its name.
        void Changed()
        {
            SaveConfig();
            LoadPictures();
            BuildFilesPage();
        }
    }

    private void Moved()
    {
        SaveConfig();
        View.InvalidateVisual();
    }

    private StackPanel Number(string label, double value, double step, Action<double> set)
    {
        var box = new NumericUpDown { Value = (decimal)Math.Clamp(value, -1e9, 1e9), Increment = (decimal)step, Width = 150 };
        box.ValueChanged += (_, _) =>
        {
            if (box.Value is not { } changed) return;
            set((double)changed);
            Moved();
        };
        var stack = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 12, 8) };
        stack.Children.AddRange([new TextBlock { Text = label }, box]);
        return stack;
    }

    private void SaveConfig()
    {
        try
        {
            _config?.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            FilesNote.Text = $"Could not save: {ex.Message}";
        }
    }

    private async Task<string?> Pick(string title, string kind, string[] patterns)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            FileTypeFilter = [new FilePickerFileType(kind) { Patterns = patterns }],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    private void OnPdfSearch(object? sender, RoutedEventArgs e) => PdfSearch(View.SelectedName);
}
