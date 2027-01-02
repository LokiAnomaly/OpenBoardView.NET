using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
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

// "Open with" in other apps, by the file's extension. Zips are left to the programs made for them; one can still be
// opened from inside the app.
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault], DataSchemes = ["content", "file"],
    DataHost = "*", DataMimeType = "*/*", DataPathPatterns =
    [
        @".*\\.brd", @".*\\..*\\.brd", @".*\\..*\\..*\\.brd",
        @".*\\.BRD", @".*\\..*\\.BRD", @".*\\..*\\..*\\.BRD",
        @".*\\.brd2", @".*\\..*\\.brd2", @".*\\..*\\..*\\.brd2",
        @".*\\.BRD2", @".*\\..*\\.BRD2", @".*\\..*\\..*\\.BRD2",
        @".*\\.cad", @".*\\..*\\.cad", @".*\\..*\\..*\\.cad",
        @".*\\.CAD", @".*\\..*\\.CAD", @".*\\..*\\..*\\.CAD",
        @".*\\.fz", @".*\\..*\\.fz", @".*\\..*\\..*\\.fz",
        @".*\\.FZ", @".*\\..*\\.FZ", @".*\\..*\\..*\\.FZ",
        @".*\\.cae", @".*\\..*\\.cae", @".*\\..*\\..*\\.cae",
        @".*\\.CAE", @".*\\..*\\.CAE", @".*\\..*\\..*\\.CAE",
        @".*\\.bdv", @".*\\..*\\.bdv", @".*\\..*\\..*\\.bdv",
        @".*\\.BDV", @".*\\..*\\.BDV", @".*\\..*\\..*\\.BDV",
        @".*\\.bvr", @".*\\..*\\.bvr", @".*\\..*\\..*\\.bvr",
        @".*\\.BVR", @".*\\..*\\.BVR", @".*\\..*\\..*\\.BVR",
        @".*\\.bvr3", @".*\\..*\\.bvr3", @".*\\..*\\..*\\.bvr3",
        @".*\\.BVR3", @".*\\..*\\.BVR3", @".*\\..*\\..*\\.BVR3",
        @".*\\.cst", @".*\\..*\\.cst", @".*\\..*\\..*\\.cst",
        @".*\\.CST", @".*\\..*\\.CST", @".*\\..*\\..*\\.CST",
        @".*\\.pcb", @".*\\..*\\.pcb", @".*\\..*\\..*\\.pcb",
        @".*\\.PCB", @".*\\..*\\.PCB", @".*\\..*\\..*\\.PCB",
        @".*\\.pcbdoc", @".*\\..*\\.pcbdoc", @".*\\..*\\..*\\.pcbdoc",
        @".*\\.PCBDOC", @".*\\..*\\.PCBDOC", @".*\\..*\\..*\\.PCBDOC",
        @".*\\.tvw", @".*\\..*\\.tvw", @".*\\..*\\..*\\.tvw",
        @".*\\.TVW", @".*\\..*\\.TVW", @".*\\..*\\..*\\.TVW",
        @".*\\.kicad_pcb", @".*\\..*\\.kicad_pcb", @".*\\..*\\..*\\.kicad_pcb",
        @".*\\.KICAD_PCB", @".*\\..*\\.KICAD_PCB", @".*\\..*\\..*\\.KICAD_PCB",
        @".*\\.bv", @".*\\..*\\.bv", @".*\\..*\\..*\\.bv",
        @".*\\.BV", @".*\\..*\\.BV", @".*\\..*\\..*\\.BV",
        @".*\\.ipc", @".*\\..*\\.ipc", @".*\\..*\\..*\\.ipc",
        @".*\\.IPC", @".*\\..*\\.IPC", @".*\\..*\\..*\\.IPC",
        @".*\\.356", @".*\\..*\\.356", @".*\\..*\\..*\\.356",
        @".*\\.356", @".*\\..*\\.356", @".*\\..*\\..*\\.356",
        @".*\\.d356", @".*\\..*\\.d356", @".*\\..*\\..*\\.d356",
        @".*\\.D356", @".*\\..*\\.D356", @".*\\..*\\..*\\.D356",
        @".*\\.ipc356", @".*\\..*\\.ipc356", @".*\\..*\\..*\\.ipc356",
        @".*\\.IPC356", @".*\\..*\\.IPC356", @".*\\..*\\..*\\.IPC356",
    ])]
// Some apps hand over a file without its name in the address, which no pattern can match. Sharing reaches the app
// then, without making it a handler of any kind of file.
[IntentFilter([Intent.ActionSend], Categories = [Intent.CategoryDefault], DataMimeType = "application/octet-stream")]
// Turning the device must not restart the activity, which would close the board.
// One instance, so that a file opened from another app arrives in the app as it is, not in a second copy of it.
[Activity(LaunchMode = LaunchMode.SingleTask, Label = "OpenBoardView.NET", Theme = "@style/AppTheme", Icon = "@drawable/icon", MainLauncher = true,
    Exported = true, ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize |
        ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.UiMode |
        ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Density)]
public class MainActivity : AvaloniaMainActivity
{
    /// <summary>A file another app asked for, until the view takes it.</summary>
    internal static global::Android.Net.Uri? Incoming { get; set; }

    internal static event Action? IncomingArrived;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        if (savedInstanceState is null) Take(Intent); // not again when Android makes the activity anew
        base.OnCreate(savedInstanceState);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        Take(intent);
    }

    private static void Take(Intent? intent)
    {
        // Coming back through the list of recent apps hands over the old request once more.
        if (intent is null || intent.Flags.HasFlag(ActivityFlags.LaunchedFromHistory)) return;
        // A shared file is in the clip data, where Android also puts it.
        var uri = intent.Action switch
        {
            Intent.ActionView => intent.Data,
            Intent.ActionSend => intent.ClipData is { ItemCount: > 0 } clip ? clip.GetItemAt(0)?.Uri : null,
            _ => null,
        };
        if (uri is null) return;
        Incoming = uri;
        IncomingArrived?.Invoke();
    }

    // The theme can be changed in Settings while the app waits behind, and not every change is announced.
    protected override void OnResume()
    {
        base.OnResume();
        (Avalonia.Application.Current as App)?.ApplyColors();
    }
}
