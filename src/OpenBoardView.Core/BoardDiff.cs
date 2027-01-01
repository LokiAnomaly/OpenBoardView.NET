namespace OpenBoardView.Core;

public enum DiffKind { Added, Removed, Reconnected }

/// <summary>What changed from an older board to a newer one, going by part, pin and net names.</summary>
public sealed record BoardDiff(
    IReadOnlyList<string> AddedParts, IReadOnlyList<string> RemovedParts, IReadOnlyList<string> ReconnectedParts,
    IReadOnlyList<string> AddedNets, IReadOnlyList<string> RemovedNets)
{
    public static BoardDiff Between(Board older, Board newer)
    {
        static Dictionary<string, string> Parts(Board b) => b.Components.Where(c => !c.IsTestPads)
            .GroupBy(c => c.Name)
            .ToDictionary(g => g.Key, g => string.Join("\n", g.SelectMany(c => c.Pins)
                .Select(p => $"{p.Name ?? p.Number}={(Board.IsConnected(p.Net) ? p.Net : "")}")
                .Order(StringComparer.Ordinal)));
        static HashSet<string> Nets(Board b) => b.Nets.Select(n => n.Key).Where(Board.IsConnected).ToHashSet();
        static List<string> Sorted(IEnumerable<string> names) => names.Order(StringComparer.OrdinalIgnoreCase).ToList();

        var (was, now) = (Parts(older), Parts(newer));
        var (oldNets, newNets) = (Nets(older), Nets(newer));
        return new(
            Sorted(now.Keys.Except(was.Keys)),
            Sorted(was.Keys.Except(now.Keys)),
            Sorted(now.Keys.Where(n => was.TryGetValue(n, out var pins) && pins != now[n])),
            Sorted(newNets.Except(oldNets)),
            Sorted(oldNets.Except(newNets)));
    }

    /// <summary>The parts to outline on the newer board, or on the older one.</summary>
    public Dictionary<string, DiffKind> Outlines(bool onNewer) =>
        (onNewer ? AddedParts : RemovedParts).Select(p => (p, onNewer ? DiffKind.Added : DiffKind.Removed))
            .Concat(ReconnectedParts.Select(p => (p, DiffKind.Reconnected)))
            .ToDictionary(x => x.Item1, x => x.Item2);
}
