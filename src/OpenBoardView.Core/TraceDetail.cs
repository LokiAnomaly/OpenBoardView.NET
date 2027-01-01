namespace OpenBoardView.Core;

/// <summary>Leaves out detail too small to see when zoomed out.</summary>
public static class TraceDetail
{
    /// <summary>
    /// Moves trace ends to a grid, then drops what shrank to nothing or became the same line twice. Chains of short
    /// pieces, such as arcs, stay joined, which leaving out each short piece would not do.
    /// </summary>
    /// <param name="cell">The grid spacing in mil; 1 or less keeps everything.</param>
    public static IEnumerable<(BoardPoint From, BoardPoint To)> Simplify(IEnumerable<Trace> traces, int cell)
    {
        if (cell <= 1) return traces.Select(t => (t.From, t.To));
        BoardPoint Snap(BoardPoint p) => new(
            (int)Math.Round((double)p.X / cell) * cell, (int)Math.Round((double)p.Y / cell) * cell);
        var seen = new HashSet<(BoardPoint, BoardPoint)>();
        var lines = new List<(BoardPoint, BoardPoint)>();
        foreach (var t in traces)
        {
            BoardPoint a = Snap(t.From), b = Snap(t.To);
            if (a == b) continue;
            if (a.X > b.X || a.X == b.X && a.Y > b.Y) (a, b) = (b, a);
            if (seen.Add((a, b))) lines.Add((a, b));
        }
        return lines;
    }
}
