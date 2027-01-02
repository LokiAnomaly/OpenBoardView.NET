using Android.App;
using Android.Content.PM;
using Android.Runtime;
using Avalonia.Android;

namespace OpenBoardView.Mobile;

[Application]
public class MainApplication : AvaloniaAndroidApplication<App>
{
    protected MainApplication(nint javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
    {
    }
}

// Turning the device must not restart the activity, which would close the board.
[Activity(Label = "OpenBoardView.NET", Theme = "@style/AppTheme", Icon = "@drawable/icon", MainLauncher = true,
    Exported = true, ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize |
        ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.UiMode |
        ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Density)]
public class MainActivity : AvaloniaMainActivity
{
}
