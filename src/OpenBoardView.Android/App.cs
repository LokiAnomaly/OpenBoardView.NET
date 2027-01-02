using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Md3.Avalonia.Icons.Lite;
using Md3.Avalonia.Themes;
using Md3.Avalonia.Themes.Dynamic;

namespace OpenBoardView.Mobile;

public class App : Avalonia.Application
{
    /// <summary>Which colour the theme was made from, shown in the menu to tell why it looks as it does.</summary>
    public string ThemeSource { get; private set; } = "";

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
    public void ApplyColors()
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
        var own = SystemColors.Read(dark);
        if (own.TryGetValue("Primary", out var primary)) seed = $"#{primary.R:X2}{primary.G:X2}{primary.B:X2}";
        ThemeSource = own.Count > 0 ? $"Colours from Android, primary {seed}" : $"Colours made from {seed}";

        // Makes every role; Android's own, where there are any, then take the place of those made.
        MdThemeManager.Apply(this, new MdThemeOptions
        {
            SeedColor = seed,
            ThemeMode = dark ? MdThemeMode.Dark : MdThemeMode.Light,
            ContrastLevel = system?.ContrastPreference == ColorContrastPreference.High
                ? MdThemeContrastLevel.High : MdThemeContrastLevel.Standard,
        }, dark);
        foreach (var (role, color) in own) Set(role, color);
        if (own.TryGetValue("Primary", out var action) && own.TryGetValue("OnPrimary", out var onAction))
        {
            Set("PrimaryAction", action);
            Set("OnPrimaryAction", onAction);
            Set("SurfaceTint", action);
        }
    }

    private void Set(string role, Color color)
    {
        Resources[$"Md.Sys.Color.{role}"] = color;
        Resources[$"Md.Sys.Color.{role}.Brush"] = new SolidColorBrush(color);
    }
}
