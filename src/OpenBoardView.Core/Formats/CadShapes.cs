namespace OpenBoardView.Core.Formats;

/// <summary>What the readers of CAD design files (KiCad, Eagle) share. Positions here are in mil, Y up.</summary>
internal static class CadShapes
{
    public static BoardPoint Point((double X, double Y) p) => new((int)Math.Round(p.X), (int)Math.Round(p.Y));

    public static void Line(BoardFile file, (double X, double Y) from, (double X, double Y) to)
    {
        var (a, b) = (Point(from), Point(to));
        if (a != b) file.Segments.Add((a, b));
    }

    /// <summary>The corners of an arc cut into straight pieces. The sweep is in radians, counterclockwise.</summary>
    public static List<(double X, double Y)> ArcPoints((double X, double Y) centre, double radius, double start,
        double sweep)
    {
        var steps = Math.Clamp((int)Math.Ceiling(Math.Abs(sweep) / 0.15), 1, 64);
        return Enumerable.Range(0, steps + 1)
            .Select(i => (centre.X + radius * Math.Cos(start + sweep * i / steps),
                          centre.Y + radius * Math.Sin(start + sweep * i / steps)))
            .ToList();
    }

    /// <summary>An arc on the outline.</summary>
    public static void Arc(BoardFile file, (double X, double Y) centre, double radius, double start, double sweep)
    {
        var points = ArcPoints(centre, radius, start, sweep);
        for (var i = 0; i + 1 < points.Count; i++) Line(file, points[i], points[i + 1]);
    }

    /// <summary>Gives a part its place, and turns it into a through-hole part if all its pads are.</summary>
    public static void Finish(Part part, IReadOnlyList<(Pin Pin, bool Through)> pins)
    {
        part.P1 = new(pins.Min(p => p.Pin.Position.X), pins.Min(p => p.Pin.Position.Y));
        part.P2 = new(pins.Max(p => p.Pin.Position.X), pins.Max(p => p.Pin.Position.Y));
        if (pins.All(p => p.Through))
        {
            part.ThroughHole = true;
            part.Side = Side.Both;
        }
    }
}
