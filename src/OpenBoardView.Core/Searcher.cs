namespace OpenBoardView.Core;

public enum SearchMode { Substring, Prefix, Whole }

/// <summary>The original's part and net search, with its "did you mean" suggestions.</summary>
public static class Searcher
{
    public static bool Matches(string value, string query, SearchMode mode) => mode switch
    {
        SearchMode.Prefix => value.StartsWith(query, StringComparison.OrdinalIgnoreCase),
        SearchMode.Whole => value.Equals(query, StringComparison.OrdinalIgnoreCase),
        _ => value.Contains(query, StringComparison.OrdinalIgnoreCase),
    };

    /// <param name="details">Also look at the manufacturer's code.</param>
    public static IReadOnlyList<Component> Parts(Board board, string query, SearchMode mode, bool details,
        int limit = int.MaxValue) => query.Length == 0 ? [] : board.Components
        .Where(c => !c.IsTestPads && (Matches(c.Name, query, mode) ||
                                      details && Matches(c.Part.ManufacturerCode ?? "", query, mode)))
        .Take(limit)
        .ToList();

    /// <param name="details">Also look at the names and numbers of the net's pins.</param>
    public static IReadOnlyList<string> Nets(Board board, string query, SearchMode mode, bool details,
        int limit = int.MaxValue) => query.Length == 0 ? [] : board.Nets
        .Where(n => Matches(n.Key, query, mode) ||
                    details && n.Any(p => Matches(p.Name ?? "", query, mode) || Matches(p.Number ?? "", query, mode)))
        .Select(n => n.Key)
        .OrderBy(n => n, NaturalOrder.Instance)
        .Take(limit)
        .ToList();

    private const int Threshold = 3;

    /// <summary>Names close to the typed one, the closest first.</summary>
    public static IReadOnlyList<string> Suggest(IEnumerable<string> names, string query, int limit = 10)
    {
        if (query.Length == 0) return [];
        var typed = query.ToLowerInvariant();
        return names
            .Select(name => (Name: name, Distance: Distance(typed, name.ToLowerInvariant())))
            .Where(n => n.Distance < Threshold)
            .OrderBy(n => n.Distance)
            .Select(n => n.Name)
            .Take(limit)
            .ToList();
    }

    /// <summary>Edit distance to the start of the name, at most one character longer than what was typed.</summary>
    private static int Distance(string typed, string name)
    {
        var length = Math.Min(typed.Length + 1, name.Length);
        var previous = Enumerable.Range(0, length + 1).ToArray();
        var current = new int[length + 1];
        for (var i = 0; i < typed.Length; i++)
        {
            current[0] = i + 1;
            for (var j = 0; j < length; j++)
                current[j + 1] = Math.Min(Math.Min(previous[j + 1] + 1, current[j] + 1),
                    previous[j] + (typed[i] == name[j] ? 0 : 1));
            (previous, current) = (current, previous);
        }
        return previous[length];
    }
}
