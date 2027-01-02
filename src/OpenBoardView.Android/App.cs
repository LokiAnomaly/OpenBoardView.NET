using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Md3.Avalonia.Icons.Lite;
using Md3.Avalonia.Themes;
using Md3.Avalonia.Themes.Dynamic;

namespace OpenBoardView.Mobile;

public class App : Avalonia.Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        // Fluent stays underneath for the plain controls, such as scroll bars.
        Styles.Add(new FluentTheme());
        Styles.Add(new MaterialTheme());
        MdThemeManager.Apply(this, new MdThemeOptions { SeedColor = "#0067C0" }, dark: true);
        MdExternalMaterialSymbolsLite.ApplyTo(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IActivityApplicationLifetime activity)
            activity.MainViewFactory = () => new MainView();
        base.OnFrameworkInitializationCompleted();
    }
}
