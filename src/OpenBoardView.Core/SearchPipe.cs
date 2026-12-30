using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace OpenBoardView.Core;

/// <summary>
/// Reverse search: "--reversesearch" hands a name, usually selected in a PDF, to the program that is already
/// running. It goes over a named pipe that only the same user can open.
/// </summary>
public static class SearchPipe
{
    private const int Longest = 256; // bytes; names are short

    /// <summary>One pipe for any window, and one for the window whose board belongs to a given PDF.</summary>
    public static string Name(string? pdfPath, string prefix = "OpenBoardView-search")
    {
        if (string.IsNullOrEmpty(pdfPath)) return prefix;
        var full = Path.GetFullPath(pdfPath);
        if (OperatingSystem.IsWindows()) full = full.ToUpperInvariant();
        return $"{prefix}-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(full)))[..16]}";
    }

    public static async Task Listen(string name, Action<string> found, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(name, PipeDirection.In,
                    NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
                var buffer = new byte[Longest];
                var length = 0;
                using var patience = CancellationTokenSource.CreateLinkedTokenSource(stop);
                patience.CancelAfter(TimeSpan.FromSeconds(2)); // a silent client must not block the next one
                int read;
                while (length < Longest && (read = await pipe.ReadAsync(buffer.AsMemory(length), patience.Token).ConfigureAwait(false)) > 0)
                    length += read;
                found(Encoding.UTF8.GetString(buffer, 0, length));
            }
            catch (OperationCanceledException) { } // closing, or the client said nothing
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Net.Sockets.SocketException)
            {
                return; // the name is taken by someone else: go without reverse search
            }
        }
    }

    /// <returns>Whether a running program took it.</returns>
    public static bool Send(string name, string term)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(1000);
            var bytes = Encoding.UTF8.GetBytes(term);
            pipe.Write(bytes, 0, Math.Min(bytes.Length, Longest));
            return true;
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
