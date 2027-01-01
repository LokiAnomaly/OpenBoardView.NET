using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace OpenBoardView.Desktop;

/// <summary>Saving what the board view shows.</summary>
public partial class MainWindow
{
    private async void OnSaveImage(object? sender, RoutedEventArgs e)
    {
        if (View.Board is null || _tab is null) return;
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save view as image",
                SuggestedFileName = Path.GetFileNameWithoutExtension(_tab.Path) + ".png",
                DefaultExtension = "png",
                FileTypeChoices = [new FilePickerFileType("PNG image") { Patterns = ["*.png"] }],
            });
            if (file is null) return;
            var scale = RenderScaling;
            using var picture = new RenderTargetBitmap(
                new PixelSize((int)Math.Ceiling(View.Bounds.Width * scale), (int)Math.Ceiling(View.Bounds.Height * scale)),
                new Vector(96 * scale, 96 * scale));
            picture.Render(View);
            await using var stream = await file.OpenWriteAsync();
            picture.Save(stream, PngBitmapEncoderOptions.Default);
            Info.Text = $"Saved {file.Name}.";
        }
        catch (Exception ex) // such as a read-only folder
        {
            Info.Text = $"Could not save the image: {ex.Message}";
        }
    }

    private void OnMeasure(object? sender, RoutedEventArgs e) => View.Measuring = MeasureButton.IsChecked == true;
}
