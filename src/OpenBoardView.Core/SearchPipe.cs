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

    private const int FailuresBeforeReport = 5;

    /// <param name="failing">
    /// Told once when the pipe keeps failing, for instance because someone else has the name. It goes on
    /// trying, less often, so reverse search comes back when the cause goes away.
    /// </param>
    public static async Task Listen(string name, Action<string> found, CancellationToken stop,
        Action<string>? failing = null)
    {
        var failures = 0;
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
                failures = 0;
                found(Encoding.UTF8.GetString(buffer, 0, length));
            }
            catch (OperationCanceledException) { } // closing, or the client said nothing
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Net.Sockets.SocketException)
            {
                // Often only a client that went away too soon, so try again, waiting longer each time.
                if (failures < int.MaxValue) failures++;
                if (failures == FailuresBeforeReport) failing?.Invoke(e.Message);
                var wait = TimeSpan.FromMilliseconds(Math.Min(100 * Math.Pow(2, failures - 1), 10_000));
                try { await Task.Delay(wait, stop).ConfigureAwait(false); }
                catch (OperationCanceledException) { }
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
