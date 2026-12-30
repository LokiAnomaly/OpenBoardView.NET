using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace OpenBoardView.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Usage: OpenBoardView [--smoke-test] [board file]
            var args = desktop.Args ?? [];
            desktop.MainWindow = new MainWindow(args.FirstOrDefault(a => !a.StartsWith("--")),
                args.Contains("--smoke-test"));
        }
        base.OnFrameworkInitializationCompleted();
    }
}
