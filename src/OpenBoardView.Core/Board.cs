namespace OpenBoardView.Core;

public sealed record Bounds(double Left, double Bottom, double Right, double Top)
{
    public double Width => Right - Left;
    public double Height => Top - Bottom;

    public static Bounds Of(IReadOnlyCollection<BoardPoint> points) => points.Count == 0
        ? new(0, 0, 0, 0)
        : new(points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));
}

public sealed record Component(Part Part, IReadOnlyList<Pin> Pins, Bounds Bounds, PartShape Shape)
{
    public string Name => Part.Name;
    public bool IsTestPads => Name.StartsWith(BoardFile.TestPadPart, StringComparison.Ordinal);
}

/// <summary>A loaded file, arranged for drawing and searching.</summary>
public sealed partial class Board
{
    private const int Margin = 200;

    public Board(BoardFile file)
    {
        Pins = file.Pins;
        var pinsByPart = file.Pins.ToLookup(p => p.Part);
        Components = file.Parts.Select((part, i) =>
        {
            var pins = pinsByPart[i + 1].ToList();
            var points = pins.Count > 0 ? pins.Select(p => p.Position).ToList() : [part.P1, part.P2];
            var bounds = Bounds.Of(points);
            var radii = file.HasPadSizes && pins.Count > 0 ? pins.Select(p => p.Radius).ToList() : null;
            var shape = PartShape.For(part.Name, pins.Select(p => p.Position).ToList(), bounds, radii);
            // The pin size comes from the file where it has real ones, else from the kind of part.
            foreach (var pin in pins)
                if (!file.HasPadSizes || pin.Radius <= 0) pin.Radius = shape.PinRadius;
            return new Component(part, pins, bounds, shape);
        }).ToList();
        DrawOrder = Components.OrderByDescending(c => c.Bounds.Width * c.Bounds.Height).ToList();
        Nets = file.Pins.Where(p => IsConnected(p.Net)).ToLookup(p => p.Net, StringComparer.OrdinalIgnoreCase);

        Segments = file.Segments;
        (Layers, Traces, Vias) = (file.Layers, file.Traces, file.Vias);
        ShowAllLayers = file.ShowAllLayers;
        Areas = file.Areas;
        TraceNets = file.Traces.Where(t => IsConnected(t.Net)).ToLookup(t => t.Net, StringComparer.OrdinalIgnoreCase);
        Outline = UprightOutline(file.Outline, file.Pins);
        if (Outline.Count < 3 && Segments.Count < 3)
        {
            var b = Bounds.Of(file.Pins.Select(p => p.Position).ToList());
            int l = (int)b.Left - Margin, r = (int)b.Right + Margin, d = (int)b.Bottom - Margin, u = (int)b.Top + Margin;
            Outline = [new(l, d), new(r, d), new(r, u), new(l, u), new(l, d)];
        }
        Bounds = Bounds.Of([.. Outline, .. Segments.SelectMany(s => new[] { s.From, s.To })]);
    }

    public IReadOnlyList<BoardPoint> Outline { get; }

    public IReadOnlyList<CopperLayer> Layers { get; }
    public bool ShowAllLayers { get; }
    public IReadOnlyList<CopperArea> Areas { get; }
    public IReadOnlyList<Trace> Traces { get; }
    public IReadOnlyList<Via> Vias { get; }
    public ILookup<string, Trace> TraceNets { get; }

    /// <summary>The net of the nearest via or trace within reach of a point, or null.</summary>
    /// <param name="layerShown">Which layers to look at.</param>
    /// <param name="reach">Extra distance around the copper that still counts, in mil.</param>
    public string? CopperNetAt(double x, double y, double reach, Func<int, bool> layerShown, bool vias)
    {
        string? found = null;
        var best = reach;
        foreach (var via in vias ? Vias : [])
        {
            var gap = Math.Sqrt(Math.Pow(via.At.X - x, 2) + Math.Pow(via.At.Y - y, 2)) - via.Radius;
            if (gap <= best && IsConnected(via.Net)) (found, best) = (via.Net, Math.Max(gap, 0));
        }
        foreach (var trace in Traces)
        {
            if (!layerShown(trace.Layer) || !IsConnected(trace.Net)) continue;
            double dx = trace.To.X - trace.From.X, dy = trace.To.Y - trace.From.Y;
            var along = Math.Clamp(((x - trace.From.X) * dx + (y - trace.From.Y) * dy) / (dx * dx + dy * dy), 0, 1);
            var gap = Math.Sqrt(Math.Pow(trace.From.X + along * dx - x, 2) + Math.Pow(trace.From.Y + along * dy - y, 2))
                      - trace.Width / 2;
            // A via lies on top of the traces that end in it.
            if (gap < best) (found, best) = (trace.Net, Math.Max(gap, 0));
        }
        return found;
    }

    /// <summary>Largest first, so that a large part never covers a small one.</summary>
    public IReadOnlyList<Component> DrawOrder { get; }
    public IReadOnlyList<(BoardPoint From, BoardPoint To)> Segments { get; }
    public IReadOnlyList<Pin> Pins { get; }
    public IReadOnlyList<Component> Components { get; }
    public ILookup<string, Pin> Nets { get; }
    public Bounds Bounds { get; }

    /// <summary>
    /// Some BRD2 files have their outline upside down. As the original does, turn it over if fewer pins
    /// fall outside it that way.
    /// </summary>
    private static IReadOnlyList<BoardPoint> UprightOutline(IReadOnlyList<BoardPoint> outline, IReadOnlyList<Pin> pins)
    {
        if (outline.Count < 3) return outline;
        var top = outline.Max(p => p.Y);
        var turned = outline.Select(p => new BoardPoint(p.X, top - p.Y)).ToList();
        var outside = CountOutside(outline, pins);
        return outside > 0 && outside > CountOutside(turned, pins) ? turned : outline;
    }

    /// <summary>Pins with an even number of outline crossings both to the left and to the right.</summary>
    private static int CountOutside(IReadOnlyList<BoardPoint> outline, IReadOnlyList<Pin> pins)
    {
        // The outline can hold several loops one after another: the step from one to the next is not an edge.
        var edges = new List<(BoardPoint A, BoardPoint B)>();
        var start = outline[0];
        var first = true;
        for (var i = 0; i < outline.Count - 1; i++)
        {
            BoardPoint a = outline[i], b = outline[i + 1];
            if (a == b) continue;
            edges.Add((a, b));
            if (!first && b == start && i < outline.Count - 2)
            {
                start = outline[i + 2];
                first = true;
                i++;
            }
            else first = false;
        }

        var outside = 0;
        foreach (var pin in pins)
        {
            var at = pin.Position;
            int left = 0, right = 0;
            foreach (var (a, b) in edges)
            {
                if (!(a.Y > at.Y && b.Y < at.Y || a.Y < at.Y && b.Y > at.Y)) continue;
                var x = a.X + (double)(b.X - a.X) * (at.Y - a.Y) / (b.Y - a.Y);
                if (x > at.X) right++;
                else if (x < at.X) left++;
            }
            if (left % 2 == 0 && right % 2 == 0) outside++;
        }
        return outside;
    }

    public static bool IsConnected(string net) =>
        net.Length > 0 && !net.StartsWith("UNCONNECTED", StringComparison.Ordinal);

    public Component ComponentOf(Pin pin) => Components[pin.Part - 1];

    /// <summary>Parts in natural order (R2 before R10), without the test pads.</summary>
    public IReadOnlyList<Component> PartList(string filter = "") => Components
        .Where(c => !c.IsTestPads && c.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
        .OrderBy(c => c.Name, NaturalOrder.Instance)
        .ToList();

    /// <summary>Connected nets in natural order.</summary>
    public IReadOnlyList<IGrouping<string, Pin>> NetList(string filter = "") => Nets
        .Where(n => n.Key.Contains(filter, StringComparison.OrdinalIgnoreCase))
        .OrderBy(n => n.Key, NaturalOrder.Instance)
        .ToList();

    /// <summary>Everything on a net with a name to list it by: part pins in natural order, then test pads.</summary>
    public IReadOnlyList<(Pin Pin, string Label)> NetPins(string net) => Nets[net]
        .Select(pin => (Pin: pin, Part: ComponentOf(pin)))
        .OrderBy(p => p.Part.IsTestPads)
        .ThenBy(p => p.Part.Name, NaturalOrder.Instance)
        .ThenBy(p => p.Pin.Name ?? p.Pin.Number ?? "", NaturalOrder.Instance)
        .Select(p => (p.Pin, p.Part.IsTestPads
            ? p.Pin.Side == Side.Both ? "Test pad" : $"Test pad ({p.Pin.Side.ToString().ToLowerInvariant()})"
            : $"{p.Part.Name}.{p.Pin.Name ?? p.Pin.Number}"))
        .ToList();

    public Component? FindComponent(string name) =>
        Components.FirstOrDefault(c => !c.IsTestPads && c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}
