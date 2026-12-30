using System.ComponentModel;
using System.Diagnostics;
using OpenBoardView.Core;

namespace OpenBoardView.Desktop;

/// <summary>
/// Searches in Evince and hears what is selected there, over D-Bus through the gdbus tool. Linux only.
/// </summary>
public sealed class EvinceLink(Action<string> selected) : IDisposable
{
    private const string Window = "/org/gnome/evince/Window/0";
    private Process? _monitor;
    private string? _owner;

    /// <returns>False if Evince could not be asked.</returns>
    public async Task<bool> Search(string pdfPath, string term, bool wholeWords, bool caseSensitive)
    {
        var found = await Call("org.gnome.evince.Daemon", "/org/gnome/evince/Daemon",
            "org.gnome.evince.Daemon.FindDocument", GVariant.Quote(new Uri(pdfPath).AbsoluteUri), "true");
        if (found is null || GVariant.FirstString(found) is not { Length: > 0 } owner) return false;

        var searched = await Call(owner, Window, "org.gnome.evince.Window.Search", GVariant.Quote(term),
            wholeWords ? "true" : "false", caseSensitive ? "true" : "false");
        Watch(owner);
        return searched is not null;
    }

    private static Process? Start(params string[] arguments)
    {
        var start = new ProcessStartInfo("gdbus") { RedirectStandardOutput = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        try { return Process.Start(start); }
        catch (Win32Exception) { return null; } // no gdbus
    }

    /// <returns>The reply, or null if the call failed.</returns>
    private static async Task<string?> Call(string destination, string path, string method, params string[] arguments)
    {
        using var process = Start(["call", "--session", "--timeout", "5", "--dest", destination,
            "--object-path", path, "--method", method, .. arguments]);
        if (process is null) return null;
        var reply = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return process.ExitCode == 0 ? reply : null;
    }

    private void Watch(string owner)
    {
        if (owner == _owner && _monitor is { HasExited: false }) return;
        Dispose();
        _monitor = Start("monitor", "--session", "--dest", owner, "--object-path", Window);
        if (_monitor is null) return;
        _owner = owner;
        _monitor.OutputDataReceived += (_, e) =>
        {
            const string signal = ".SelectionChanged ";
            var at = e.Data?.IndexOf(signal, StringComparison.Ordinal) ?? -1;
            if (at >= 0 && GVariant.FirstString(e.Data![(at + signal.Length)..]) is { } text) selected(text);
        };
        _monitor.BeginOutputReadLine();
    }

    public void Dispose()
    {
        try { _monitor?.Kill(); }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception) { } // already gone
        _monitor?.Dispose();
        _monitor = null;
    }
}
