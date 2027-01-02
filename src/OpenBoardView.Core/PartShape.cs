namespace OpenBoardView.Core;

public readonly record struct PointD(double X, double Y);

/// <summary>
/// How a part is drawn, ported from BoardView::DrawParts. The size limits were found by the original
/// authors by trial and error.
/// </summary>
/// <param name="Outline">Four corners.</param>
/// <param name="Hull">A line around the pins, for some parts.</param>
/// <param name="PinRadius">Radius for this part's pins, in mil.</param>
/// <param name="Circle">Centre and radius of the mark on larger capacitors.</param>
public sealed record PartShape(
    IReadOnlyList<PointD> Outline,
    IReadOnlyList<PointD> Hull,
    double PinRadius,
    (PointD Centre, double Radius)? Circle)
{
    public const double DefaultPinRadius = 7;

    /// <summary>Whether the outline is a rectangle along the board's axes, which is quicker to draw as one.</summary>
    public bool Upright { get; } = Outline.Count == 4 && Enumerable.Range(0, 4).All(i =>
        Math.Abs(Outline[i].X - Outline[(i + 1) % 4].X) < 0.01 || Math.Abs(Outline[i].Y - Outline[(i + 1) % 4].Y) < 0.01);
    private const double BoxMargin = 10;

    // Distance between the outermost pins (exclusive limits) and the pin radius that suits it.
    private static readonly (double From, double To, double Radius)[] Passives =
    [
        (52, 57, 15), (247, 253, 50), (195, 199, 50), (165, 169, 35), (101, 109, 30),
        (108, 112, 30), (64, 68, 25), (18, 22, 5), (28, 32, 10),
    ];

    /// <param name="padRadii">The real pad radius of each pin, where the file has them.</param>
    public static PartShape For(string name, IReadOnlyList<BoardPoint> pins, Bounds bounds,
        IReadOnlyList<double>? padRadii = null)
    {
        var count = pins.Count;
        bool Starts(string letters) => name.Take(2).Any(letters.Contains);

        var distance = Math.Sqrt(bounds.Width * bounds.Width + bounds.Height * bounds.Height);
        var pinRadius = DefaultPinRadius;
        var margin = BoxMargin;
        if (count < 4 && name.Length > 0 && name[0] is not ('U' or 'Q'))
            foreach (var p in Passives)
                if (distance > p.From && distance < p.To) { pinRadius = p.Radius; margin = p.Radius; break; }

        // Each pin needs room for its own pad only: one large pad in the middle must not widen every side.
        double Margin(int pin) => Math.Max(margin, padRadii?[pin] ?? 0);
        double left = bounds.Left - margin, right = bounds.Right + margin;
        double bottom = bounds.Bottom - margin, top = bounds.Top + margin;
        for (var i = 0; i < count; i++)
        {
            left = Math.Min(left, pins[i].X - Margin(i));
            right = Math.Max(right, pins[i].X + Margin(i));
            bottom = Math.Min(bottom, pins[i].Y - Margin(i));
            top = Math.Max(top, pins[i].Y + Margin(i));
        }
        PointD[] box = [new(left, bottom), new(right, bottom), new(right, top), new(left, top)];
        var all = pins.Select(p => new PointD(p.X, p.Y)).ToArray();

        if (count == 3 && (right - left) / (top - bottom) > 0.5 && Starts("DQZ"))
            return new(box, all, pinRadius, null);

        if (count is 2 or 3 && Starts("CRLD"))
        {
            PointD a = all[0], b = all[1];
            var angle = Math.Atan2(b.Y - a.Y, b.X - a.X);
            double acrossA = Margin(0), acrossB = Margin(1), along = Math.Max(acrossA, acrossB);
            (PointD, double)? circle = null;
            // The sizes of inductor and capacitor bodies are guesses, for files that do not give pad sizes.
            if (padRadii is null && Starts("L") && distance > 50)
            {
                pinRadius = 15;
                (acrossA, acrossB) = (15, 15);
                along = distance / 2;
            }
            else if (padRadii is null && Starts("C") && distance > 90)
            {
                pinRadius = 15;
                (acrossA, acrossB) = (15, 15);
                along = distance / 4;
                circle = (new((a.X + b.X) / 2, (a.Y + b.Y) / 2), distance / 3);
            }
            PointD[] corners =
            [
                Rotate(new(a.X - acrossA, a.Y - along), a, angle), Rotate(new(a.X - acrossA, a.Y + along), a, angle),
                Rotate(new(b.X + acrossB, b.Y + along), b, angle), Rotate(new(b.X + acrossB, b.Y - along), b, angle),
            ];
            return new(corners, [], pinRadius, circle);
        }

        // Connectors and ICs may sit at an angle: use the smallest rectangle around the pins.
        if (count >= 4 && (Starts("UJL") || name.StartsWith("CN", StringComparison.Ordinal)))
        {
            var hull = ConvexHull(all);
            if (hull.Count >= 3)
            {
                // Tilt the box only when that is clearly tighter. Parts with pins scattered over the
                // board would otherwise be drawn as large slanted shapes across everything else.
                var tilted = SmallestRectangle(hull, all, Margin);
                if (Area(tilted) < 0.8 * Area(box)) return new(tilted, [], pinRadius, null);
            }
        }
        return new(box, [], pinRadius, null);
    }

    private static double Area(PointD[] r) =>
        Math.Sqrt(Math.Pow(r[1].X - r[0].X, 2) + Math.Pow(r[1].Y - r[0].Y, 2)) *
        Math.Sqrt(Math.Pow(r[2].X - r[1].X, 2) + Math.Pow(r[2].Y - r[1].Y, 2));

    private static PointD Rotate(PointD p, PointD origin, double angle)
    {
        double x = p.X - origin.X, y = p.Y - origin.Y, cos = Math.Cos(angle), sin = Math.Sin(angle);
        return new(origin.X + x * cos - y * sin, origin.Y + x * sin + y * cos);
    }

    /// <summary>Counterclockwise, without points that lie on an edge (monotone chain).</summary>
    public static List<PointD> ConvexHull(IReadOnlyList<PointD> points)
    {
        var sorted = points.Distinct().OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        if (sorted.Count < 3) return sorted;
        var hull = new List<PointD>();
        void Half(IEnumerable<PointD> run)
        {
            var start = hull.Count;
            foreach (var p in run)
            {
                while (hull.Count >= start + 2 && Cross(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }
            hull.RemoveAt(hull.Count - 1); // the other half starts here
        }
        Half(sorted);
        Half(Enumerable.Reverse(sorted));
        return hull;
    }

    private static double Cross(PointD o, PointD a, PointD b) =>
        (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);

    /// <summary>The rectangle of least area shares a side with the hull, so try each side.</summary>
    private static PointD[] SmallestRectangle(List<PointD> hull, PointD[] pins, Func<int, double> margin)
    {
        var best = double.MaxValue;
        PointD[] result = [];
        var zero = new PointD(0, 0);
        for (var i = 0; i < hull.Count; i++)
        {
            var next = hull[(i + 1) % hull.Count];
            var angle = Math.Atan2(next.Y - hull[i].Y, next.X - hull[i].X);
            var turned = hull.Select(p => Rotate(p, zero, -angle)).ToList();
            double l = turned.Min(p => p.X), r = turned.Max(p => p.X), b = turned.Min(p => p.Y), t = turned.Max(p => p.Y);
            var area = (r - l) * (t - b);
            if (area >= best) continue;
            best = area;
            for (var j = 0; j < pins.Length; j++)
            {
                var pin = Rotate(pins[j], zero, -angle);
                var room = margin(j);
                l = Math.Min(l, pin.X - room); r = Math.Max(r, pin.X + room);
                b = Math.Min(b, pin.Y - room); t = Math.Max(t, pin.Y + room);
            }
            result = [Rotate(new(l, b), zero, angle), Rotate(new(r, b), zero, angle),
                      Rotate(new(r, t), zero, angle), Rotate(new(l, t), zero, angle)];
        }
        return result;
    }
}
