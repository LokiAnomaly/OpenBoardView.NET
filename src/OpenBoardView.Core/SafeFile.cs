namespace OpenBoardView.Core;

/// <summary>Writes a file so that an interrupted save cannot destroy it, keeping the version before as a backup.</summary>
public static class SafeFile
{
    public static string Backup(string path) => path + ".bak";

    /// <param name="usable">Whether a text is intact. A damaged file never replaces the backup.</param>
    public static void Write(string path, string text, Func<string, bool> usable)
    {
        // One name per process, so that two windows do not write into the same file.
        var temporary = $"{path}.{Environment.ProcessId}.tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write))
            {
                stream.Write(System.Text.Encoding.UTF8.GetBytes(text));
                stream.Flush(flushToDisk: true);
            }
            if (File.Exists(path) && usable(File.ReadAllText(path))) File.Copy(path, Backup(path), overwrite: true);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary); // already gone when the move worked
        }
    }

    /// <summary>The file, or its backup when the file is missing or damaged; null if neither will do.</summary>
    public static string? Read(string path, Func<string, bool> usable)
    {
        foreach (var candidate in new[] { path, Backup(path) })
        {
            try
            {
                var text = File.ReadAllText(candidate);
                if (usable(text)) return text;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }
}
