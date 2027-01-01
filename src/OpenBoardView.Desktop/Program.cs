using Avalonia;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // "--reversesearch [PDF] <name>" hands a name to the running program and does not open a window.
        if (args.Length > 0 && args[0] == "--reversesearch")
        {
            var withPdf = args.Length > 2 && args[1].EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
            var term = string.Join(' ', args.Skip(withPdf ? 2 : 1));
            return SearchPipe.Send(SearchPipe.Name(withPdf ? args[1] : null), term) ? 0 : 2;
        }
        // Makes Avalonia publish the timings shown in the frame time graphs; they cost nothing unwatched.
        AppContext.SetSwitch("Avalonia.Diagnostics.Diagnostic.IsEnabled", true);
        return AppBuilder.Configure<App>().UsePlatformDetect()
            // Room on the graphics card for large boards; the usual limit is about 28 MB.
            .With(new SkiaOptions { MaxGpuResourceSizeBytes = 256L * 1024 * 1024 })
            .LogToTrace().StartWithClassicDesktopLifetime(args);
    }
}
