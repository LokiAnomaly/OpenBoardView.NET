using System.Runtime.InteropServices;
using System.Text;

namespace OpenBoardView.Desktop;

/// <summary>Tells a running SumatraPDF to search, over DDE as the original does. Windows only.</summary>
internal static class SumatraDde
{
    private delegate IntPtr Callback(uint type, uint format, IntPtr conversation, IntPtr first, IntPtr second,
        IntPtr data, IntPtr extra1, IntPtr extra2);

    private const uint ClientOnly = 0x10, Execute = 0x4050, Timeout = 3000;
    private const int Unicode = 1200;
    private static readonly Callback Ignore = (_, _, _, _, _, _, _, _) => IntPtr.Zero;

    [DllImport("user32.dll")]
    private static extern uint DdeInitializeW(ref uint instance, Callback callback, uint command, uint reserved);

    [DllImport("user32.dll")]
    private static extern bool DdeUninitialize(uint instance);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DdeCreateStringHandleW(uint instance, string text, int codePage);

    [DllImport("user32.dll")]
    private static extern bool DdeFreeStringHandle(uint instance, IntPtr handle);

    [DllImport("user32.dll")]
    private static extern IntPtr DdeConnect(uint instance, IntPtr service, IntPtr topic, IntPtr context);

    [DllImport("user32.dll")]
    private static extern bool DdeDisconnect(IntPtr conversation);

    [DllImport("user32.dll")]
    private static extern IntPtr DdeClientTransaction(byte[] data, uint length, IntPtr conversation, IntPtr item,
        uint format, uint type, uint timeout, IntPtr result);

    /// <returns>False if no SumatraPDF answered.</returns>
    public static bool Search(string pdfPath, string term, bool wholeWords, bool caseSensitive)
    {
        // A quote would end the string and let a name from a board file add commands of its own.
        term = term.Replace("\"", "");
        if (wholeWords) term = $" {term} ";

        uint instance = 0;
        if (DdeInitializeW(ref instance, Ignore, ClientOnly, 0) != 0) return false;
        try
        {
            var service = DdeCreateStringHandleW(instance, "SUMATRA", Unicode);
            var topic = DdeCreateStringHandleW(instance, "control", Unicode);
            var conversation = DdeConnect(instance, service, topic, IntPtr.Zero);
            DdeFreeStringHandle(instance, service);
            DdeFreeStringHandle(instance, topic);
            if (conversation == IntPtr.Zero) return false;

            bool Run(string command)
            {
                var bytes = Encoding.Unicode.GetBytes(command + "\0");
                return DdeClientTransaction(bytes, (uint)bytes.Length, conversation, IntPtr.Zero, 0, Execute,
                    Timeout, IntPtr.Zero) != IntPtr.Zero;
            }

            var done = Run($"[Open(\"{pdfPath}\",0,1,0)]") &&
                       Run($"[Search(\"{pdfPath}\",\"{term}\",{(caseSensitive ? 1 : 0)})]");
            DdeDisconnect(conversation);
            return done;
        }
        finally
        {
            DdeUninitialize(instance);
        }
    }
}
