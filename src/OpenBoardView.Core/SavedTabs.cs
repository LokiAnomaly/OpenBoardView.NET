namespace OpenBoardView.Core;

/// <summary>The list of tabs to open again next time.</summary>
public static class SavedTabs
{
    /// <summary>
    /// Whether a board that could not be opened is only out of reach, as on a drive that is not plugged in: its
    /// folder is gone too. A file missing from a folder that is there was moved or deleted.
    /// </summary>
    public static bool OutOfReach(string path) =>
        !File.Exists(path) && Path.GetDirectoryName(path) is { Length: > 0 } folder && !Directory.Exists(folder);

    /// <summary>
    /// The open boards, with those out of reach put back where they were: after the nearest board before them
    /// that is still listed.
    /// </summary>
    public static List<string> Keeping(IReadOnlyList<string> before, IReadOnlyList<string> open,
        IReadOnlyCollection<string> away)
    {
        var kept = open.ToList();
        var after = 0;
        foreach (var path in before)
        {
            var at = kept.IndexOf(path);
            if (at >= 0) after = at + 1;
            else if (away.Contains(path)) kept.Insert(after++, path);
        }
        return kept;
    }
}
