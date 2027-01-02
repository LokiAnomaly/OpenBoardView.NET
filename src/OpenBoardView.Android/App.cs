using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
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
        RequestedThemeVariant = ThemeVariant.Default; // light or dark, as the phone is set
        // Fluent stays underneath for the plain controls, such as scroll bars.
        Styles.Add(new FluentTheme());
        Styles.Add(new MaterialTheme());
        ApplyColors();
        MdExternalMaterialSymbolsLite.ApplyTo(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (PlatformSettings is { } settings) settings.ColorValuesChanged += (_, _) => ApplyColors();
        ApplyColors();
        if (ApplicationLifetime is IActivityApplicationLifetime activity)
            activity.MainViewFactory = () => new MainView();
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Makes the Material colours from the phone's theme.</summary>
    private void ApplyColors()
    {
        var system = PlatformSettings?.GetColorValues();
        var dark = system?.ThemeVariant != PlatformThemeVariant.Light;
        // Android takes colours from the wallpaper from version 12. Before that the accent is only the app's own.
        var seed = "#0067C0";
        if (system is not null && OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            var accent = system.AccentColor1;
            seed = $"#{accent.R:X2}{accent.G:X2}{accent.B:X2}";
        }
        MdThemeManager.Apply(this, new MdThemeOptions
        {
            SeedColor = seed,
            ThemeMode = dark ? MdThemeMode.Dark : MdThemeMode.Light,
            ContrastLevel = system?.ContrastPreference == ColorContrastPreference.High
                ? MdThemeContrastLevel.High : MdThemeContrastLevel.Standard,
        }, dark);
    }
}
