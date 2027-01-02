using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace OpenBoardView.Mobile;

public class App : Avalonia.Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        // Some phones hand over a white accent colour, which hides the white text of a button that is on.
        var on = new SolidColorBrush(Color.Parse("#0067C0"));
        foreach (var state in new[] { "", "PointerOver", "Pressed" })
            Resources["ToggleButtonBackgroundChecked" + state] = on;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IActivityApplicationLifetime activity)
            activity.MainViewFactory = () => new MainView();
        base.OnFrameworkInitializationCompleted();
    }
}
