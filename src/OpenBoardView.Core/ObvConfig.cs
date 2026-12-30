namespace OpenBoardView.Core;

/// <summary>The original's "name = value" files: obv.conf and the .conf next to a board.</summary>
public static class ObvConfig
{
    public static Dictionary<string, string> Read(string path)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(path))
            if (Split(line) is var (name, value)) values.TryAdd(name, value); // the first one counts
        return values;
    }

    private static (string Name, string Value)? Split(string line)
    {
        var equals = line.IndexOf('=');
        if (equals <= 0 || line.StartsWith('#')) return null;
        return (line[..equals].TrimEnd(), line[(equals + 1)..].Trim());
    }

    /// <summary>Replaces the given values and keeps every other line.</summary>
    public static void Write(string path, IReadOnlyDictionary<string, string> changes)
    {
        var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : [];
        var left = new Dictionary<string, string>(changes);
        for (var i = 0; i < lines.Count; i++)
            if (Split(lines[i]) is var (name, _) && left.Remove(name, out var value))
                lines[i] = $"{name} = {value}";
        lines.AddRange(left.Select(c => $"{c.Key} = {c.Value}"));
        File.WriteAllLines(path, lines);
    }
}
