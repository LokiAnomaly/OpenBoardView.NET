namespace OpenBoardView.Core;

/// <summary>
/// Copies of the files opened last, for systems where a picked file cannot be opened again later.
/// Each is in a folder of its own, so that it keeps its name; the folder's number gives the order.
/// </summary>
public sealed class RecentCopies(string folder, int kept = 8)
{
    /// <summary>The copies, the one used last first.</summary>
    public IReadOnlyList<string> List() => !Directory.Exists(folder) ? [] : Directory.GetDirectories(folder)
        .Select(d => (Number: long.TryParse(Path.GetFileName(d), out var n) ? n : -1, File: Directory.GetFiles(d).FirstOrDefault()))
        .Where(e => e.Number >= 0 && e.File is not null)
        .OrderByDescending(e => e.Number)
        .Select(e => e.File!)
        .ToList();

    /// <summary>Copies a file in as the newest. It may be one of the copies, which then moves to the front.</summary>
    public void Keep(string path)
    {
        var before = List();
        var newest = before.Count == 0 ? 0 : long.Parse(Path.GetFileName(Path.GetDirectoryName(before[0])!));
        var home = Path.Combine(folder, (newest + 1).ToString());
        Directory.CreateDirectory(home);
        var copy = Path.Combine(home, Path.GetFileName(path));
        File.Copy(path, copy, overwrite: true);

        var content = File.ReadAllBytes(copy);
        var others = 0;
        foreach (var old in before)
        {
            var same = Path.GetFileName(old) == Path.GetFileName(copy) && File.ReadAllBytes(old).AsSpan().SequenceEqual(content);
            if (same || ++others >= kept) Directory.Delete(Path.GetDirectoryName(old)!, recursive: true);
        }
    }

    public void Clear()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }
}
