using Avalonia.Interactivity;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

public partial class MainWindow
{
    private string _releaseUrl = UpdateCheck.ReleasesPage;

    private async void OnCheckForUpdates(object? sender, RoutedEventArgs e)
    {
        UpdateButton.IsEnabled = false;
        DownloadButton.IsVisible = false;
        UpdateStatus.Text = "Checking…";
        try
        {
            var release = await UpdateCheck.LatestAsync();
            var current = typeof(MainWindow).Assembly.GetName().Version!;
            var running = new Version(current.Major, current.Minor, current.Build);
            if (release is null)
                UpdateStatus.Text = "No releases have been published yet.";
            else if (release.Version > running)
            {
                _releaseUrl = release.Url;
                UpdateStatus.Text = $"Version {release.Version} is available.";
                DownloadButton.IsVisible = true;
            }
            else
                UpdateStatus.Text = "You have the latest version.";
        }
        // An async void handler must not let anything escape, or the program closes.
        catch (Exception error)
        {
            UpdateStatus.Text = $"Could not check for updates: {error.Message}";
        }
        finally
        {
            UpdateButton.IsEnabled = true;
        }
    }

    private async void OnOpenRelease(object? sender, RoutedEventArgs e) =>
        await Launcher.LaunchUriAsync(new Uri(_releaseUrl));
}
