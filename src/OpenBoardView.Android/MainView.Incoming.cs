namespace OpenBoardView.Mobile;

public partial class MainView
{
    /// <summary>Opens the file another app handed over, if there is one waiting.</summary>
    private async void OpenIncoming()
    {
        if (MainActivity.Incoming is not { } uri) return;
        MainActivity.Incoming = null;
        try
        {
            if (global::Android.App.Application.Context.ContentResolver is not { } resolver) return;
            _drawer.IsOpen = false;

            // The address often ends in a number; the name, with the extension, has to be asked for.
            string? name = null;
            if (uri.Scheme == "content")
            {
                using var row = resolver.Query(uri, ["_display_name"], null, null, null);
                if (row?.MoveToFirst() == true) name = row.GetString(0);
            }
            await OpenCopy(name ?? uri.LastPathSegment ?? "board",
                () => Task.FromResult(resolver.OpenInputStream(uri) ?? throw new IOException("No access to it.")));
        }
        catch (Exception e) // another app's file may be gone, or not ours to read
        {
            Say($"Could not open the file: {e.Message}");
        }
    }
}
