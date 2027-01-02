namespace OpenBoardView.Core;

public enum SearchMode { Substring, Prefix, Whole }

public enum FindKind { All, Parts, Nets }

/// <summary>A part or a net in a list to pick from.</summary>
public sealed record Hit(string Name, bool IsNet, string Detail);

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
    /// <param name="limit">With a limit, the best matches come first, so that an exact one is never cut off.</param>
    public static IReadOnlyList<Component> Parts(Board board, string query, SearchMode mode, bool details,
        int limit = int.MaxValue)
    {
        if (query.Length == 0) return [];
        var found = board.Components.Where(c => !c.IsTestPads && (Matches(c.Name, query, mode) ||
            details && Matches(c.Part.ManufacturerCode ?? "", query, mode)));
        if (limit != int.MaxValue)
            found = found.OrderBy(c => Closeness(c.Name, query)).ThenBy(c => c.Name, NaturalOrder.Instance).Take(limit);
        return found.ToList();
    }

    /// <param name="details">Also look at the names and numbers of the net's pins.</param>
    /// <param name="limit">With a limit, the best matches come first, so that an exact one is never cut off.</param>
    public static IReadOnlyList<string> Nets(Board board, string query, SearchMode mode, bool details,
        int limit = int.MaxValue)
    {
        if (query.Length == 0) return [];
        var found = board.Nets
            .Where(n => Matches(n.Key, query, mode) ||
                        details && n.Any(p => Matches(p.Name ?? "", query, mode) || Matches(p.Number ?? "", query, mode)))
            .Select(n => n.Key);
        found = limit == int.MaxValue
            ? found.OrderBy(n => n, NaturalOrder.Instance)
            : found.OrderBy(n => Closeness(n, query)).ThenBy(n => n, NaturalOrder.Instance).Take(limit);
        return found.ToList();
    }

    /// <summary>The exact name, then names starting with what was typed, names holding it, and the rest.</summary>
    private static int Closeness(string name, string query) =>
        name.Equals(query, StringComparison.OrdinalIgnoreCase) ? 0
        : Matches(name, query, SearchMode.Prefix) ? 1
        : Matches(name, query, SearchMode.Substring) ? 2 : 3;

    /// <summary>
    /// Parts and nets to pick from as a name is typed: the exact name first, then names starting with it,
    /// names containing it, and parts by their manufacturer's code. Everything when nothing is typed.
    /// </summary>
    public static IReadOnlyList<Hit> Lookup(Board board, string query, FindKind kind)
    {
        int Rank(string name) =>
            name.Equals(query, StringComparison.OrdinalIgnoreCase) && query.Length > 0 ? 0
            : Matches(name, query, SearchMode.Prefix) ? 1
            : Matches(name, query, SearchMode.Substring) ? 2 : 4;

        var parts = kind == FindKind.Nets ? [] : board.Components.Where(c => !c.IsTestPads)
            .Select(c => (Rank: Rank(c.Name) is var rank && rank == 4 &&
                                Matches(c.Part.ManufacturerCode ?? "", query, SearchMode.Substring) ? 3 : rank,
                Hit: Of(c)));
        var nets = kind == FindKind.Parts ? [] : board.Nets
            .Select(n => (Rank: Rank(n.Key), Hit: Of(n)));

        return parts.Concat(nets)
            .Where(h => h.Rank < 4)
            .OrderBy(h => h.Rank)
            .ThenBy(h => h.Hit.IsNet)
            .ThenBy(h => h.Hit.Name, NaturalOrder.Instance)
            .Select(h => h.Hit)
            .ToList();
    }

    /// <summary>For a name that turned up nothing: the parts and nets spelled nearly like it.</summary>
    public static IReadOnlyList<Hit> Near(Board board, string query, FindKind kind)
    {
        var parts = kind == FindKind.Nets ? []
            : Suggest(board.Components.Where(c => !c.IsTestPads).Select(c => c.Name), query)
                .Select(name => Of(board.FindComponent(name)!));
        var nets = kind == FindKind.Parts ? []
            : Suggest(board.Nets.Select(n => n.Key), query).Select(name => new Hit(name, true, $"Net \u00b7 {Count(board.Nets[name].Count())}"));
        return parts.Concat(nets).ToList();
    }

    private static Hit Of(Component part) => new(part.Name, false,
        $"Part \u00b7 {Count(part.Pins.Count)} \u00b7 {(part.Part.Side == Side.Both ? "both sides" : part.Part.Side.ToString().ToLowerInvariant())}" +
        (string.IsNullOrEmpty(part.Part.ManufacturerCode) ? "" : $" \u00b7 {part.Part.ManufacturerCode}"));

    private static Hit Of(IGrouping<string, Pin> net) => new(net.Key, true, $"Net \u00b7 {Count(net.Count())}");

    private static string Count(int pins) => pins == 1 ? "1 pin" : $"{pins} pins";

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
