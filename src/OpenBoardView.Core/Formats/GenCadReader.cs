using System.Globalization;
using System.Text;

namespace OpenBoardView.Core.Formats;

/// <summary>
/// Port of FileFormats/GenCADFile.cpp. The original parses with a grammar; GenCAD is line based,
/// so this reads it line by line.
/// </summary>
public static class GenCadReader
{
    public static bool Matches(ReadOnlySpan<byte> data) =>
        data.IndexOf("GENCAD"u8) >= 0 && data.IndexOf("$HEADER"u8) >= 0;

    private sealed record Line(string Keyword, List<string> Args, string Rest);
    private sealed record ShapePin(string Name, string Pad, bool PadQuoted, double X, double Y);
    private sealed record PadStack(bool Drilled, Side Side);

    public static BoardFile Read(byte[] data)
    {
        var sections = Sections(data);
        List<Line> Section(string name) => sections.GetValueOrDefault(name) ?? [];
        foreach (var needed in new[] { "HEADER", "SHAPES", "COMPONENTS", "SIGNALS" })
            if (!sections.ContainsKey(needed))
                throw new InvalidDataException($"The GenCAD file has no ${needed} section.");

        var file = new BoardFile { ShowAllLayers = true };
        var unit = Units(Section("HEADER"));
        int Mil(double value) => (int)unit(value);
        BoardPoint Point(Line l, int at) => new(Mil(Number(l, at)), Mil(Number(l, at + 1)));

        ReadOutline(file, Section("BOARD"), Point, Mil);

        // Net of each (component, pin).
        var signals = new Dictionary<(string, string), string>();
        var signal = "";
        foreach (var l in Section("SIGNALS"))
        {
            if (l.Keyword == "SIGNAL") signal = Unquote(l.Rest);
            else if (l.Keyword == "NODE" && l.Args.Count >= 2) signals[(l.Args[0], l.Args[1])] = signal;
        }

        var padStacks = PadStacks(Section("PADSTACKS"));
        var shapes = Shapes(Section("SHAPES"));
        ReadComponents(file, Section("COMPONENTS"), shapes, padStacks, signals, Point, unit);

        ReadTraces(file, Section("TRACKS"), Section("ROUTES"), Point, unit);

        // Test pads: the vias of the routes, shown on both sides.
        var route = "";
        foreach (var l in Section("ROUTES"))
        {
            if (l.Keyword == "ROUTE") route = Unquote(l.Rest);
            else if (l.Keyword == "VIA" && l.Args.Count >= 3)
                file.Nails.Add(new Nail { Probe = 1, Position = Point(l, 1), Side = Side.Both, Net = route });
        }

        file.Parts.Add(new Part { Name = BoardFile.TestPadPart, Side = Side.Bottom });
        file.Parts.Add(new Part { Name = BoardFile.TestPadPart, Side = Side.Top });
        foreach (var nail in file.Nails)
            file.Pins.Add(new Pin
            {
                Position = nail.Position, Side = Side.Both, Part = file.Parts.Count,
                Probe = nail.Probe, Net = nail.Net, Radius = 0.5,
            });
        return file;
    }

    private static void ReadTraces(BoardFile file, List<Line> tracks, List<Line> routes,
        Func<Line, int, BoardPoint> point, Func<double, double> unit)
    {
        var widths = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var l in tracks)
            if (l.Keyword == "TRACK" && l.Args.Count >= 2) widths[l.Args[0]] = unit(Number(l, 1));

        var net = "";
        var width = 5.0;
        var layerName = "";
        foreach (var l in routes)
        {
            if (l.Keyword == "ROUTE") net = Unquote(l.Rest);
            else if (l.Keyword == "TRACK") width = widths.GetValueOrDefault(l.Args.FirstOrDefault() ?? "", 5);
            else if (l.Keyword == "LAYER") layerName = l.Args.FirstOrDefault() ?? "";
            else if (l.Keyword == "LINE" && l.Args.Count >= 4 && IsCopper(layerName))
                file.AddTrace(point(l, 0), point(l, 2), width, Layer(), net);
            else if (l.Keyword == "ARC" && l.Args.Count >= 6 && IsCopper(layerName))
            {
                var points = ArcPoints(point(l, 0), point(l, 2), point(l, 4));
                for (var i = 0; i + 1 < points.Count; i++)
                    file.AddTrace(points[i], points[i + 1], width, Layer(), net);
            }
        }

        static bool IsCopper(string name) =>
            name is "TOP" or "BOTTOM" || name.StartsWith("INNER", StringComparison.Ordinal);
        int Layer() => file.LayerOf(layerName,
            layerName == "TOP" ? Side.Top : layerName == "BOTTOM" ? Side.Bottom : Side.Both);
    }

    private static void ReadComponents(BoardFile file, List<Line> lines,
        Dictionary<string, List<ShapePin>> shapes, Dictionary<string, PadStack> padStacks,
        Dictionary<(string, string), string> signals, Func<Line, int, BoardPoint> point, Func<double, double> unit)
    {
        var seen = new HashSet<(Side, BoardPoint, string)>();
        var start = lines.FindIndex(l => l.Keyword == "COMPONENT");
        while (start >= 0)
        {
            var next = lines.FindIndex(start + 1, l => l.Keyword == "COMPONENT");
            var block = lines.GetRange(start, (next < 0 ? lines.Count : next) - start);
            start = next;

            var name = block[0].Args.FirstOrDefault() ?? "";
            var place = block.FirstOrDefault(l => l.Keyword == "PLACE");
            var position = place is null ? default : point(place, 0);
            var angle = block.FirstOrDefault(l => l.Keyword == "ROTATION") is { } r ? Number(r, 0) : 0;
            var side = block.FirstOrDefault(l => l.Keyword == "LAYER")?.Args.FirstOrDefault() switch
            {
                "TOP" => Side.Top,
                "BOTTOM" => Side.Bottom,
                _ => Side.Both,
            };
            var part = new Part { Name = name, Side = side, P1 = position, P2 = position };

            // The part info: the device name, then the shape. Spaces in the name become "_", as in the original.
            if (block.FirstOrDefault(l => l.Keyword == "DEVICE") is { Rest.Length: > 0 } device)
                part.ManufacturerCode = Unquote(device.Rest).Replace(' ', '_');

            var reference = block.FirstOrDefault(l => l.Keyword == "SHAPE");
            if (reference is { Args.Count: > 0 })
            {
                var shape = reference.Args[0];
                // Some exporters write the same component twice.
                if (!seen.Add((side, position, shape))) continue;
                if (shape.Length > 0)
                    part.ManufacturerCode = part.ManufacturerCode is { Length: > 0 } info ? $"{info} SHAPE {shape}" : shape;
                if (shapes.TryGetValue(shape, out var pins))
                {
                    var mirrorX = reference.Args.ElementAtOrDefault(1) == "MIRRORX";
                    var mirrorY = reference.Args.ElementAtOrDefault(1) == "MIRRORY";
                    var flip = reference.Args.ElementAtOrDefault(2) == "FLIP";
                    part.ThroughHole = pins.Any(p => padStacks.TryGetValue(p.Pad, out var s) && s.Drilled);

                    var radians = angle * (Math.PI / 180);
                    if (mirrorX != mirrorY) radians = Math.PI - radians;
                    double cos = Math.Cos(radians), sin = Math.Sin(radians);
                    foreach (var p in pins)
                    {
                        int dx = (int)unit(p.X), dy = (int)unit(p.Y);
                        var pinSide = !p.PadQuoted && padStacks.TryGetValue(p.Pad, out var stack) ? stack.Side : side;
                        if (flip) pinSide = pinSide == Side.Top ? Side.Bottom : pinSide == Side.Bottom ? Side.Top : pinSide;
                        file.Pins.Add(new Pin
                        {
                            Part = file.Parts.Count + 1,
                            Position = new BoardPoint(
                                (int)(position.X + (mirrorX ? -1 : 1) * (dx * cos - dy * sin)),
                                (int)(position.Y + (mirrorY ? -1 : 1) * (dx * sin + dy * cos))),
                            Side = pinSide,
                            Number = p.Name,
                            Radius = 0.5,
                            Net = signals.TryGetValue((name, p.Name), out var net) ? net : "UNCONNECTED",
                        });
                    }
                    if (part.ThroughHole) part.Side = Side.Both;
                }
            }
            file.Parts.Add(part);
        }
    }

    private static void ReadOutline(BoardFile file, List<Line> lines, Func<Line, int, BoardPoint> point, Func<double, int> mil)
    {
        var inGroup = false; // lines that follow ARTWORK, CUTOUT or MASK are not part of the outline
        foreach (var l in lines)
        {
            switch (l.Keyword)
            {
                case "ARTWORK" or "CUTOUT" or "MASK":
                    inGroup = true;
                    break;
                case "ATTRIBUTE" or "TEXT" or "THICKNESS":
                    inGroup = false;
                    break;
                case "LINE" when !inGroup && l.Args.Count >= 4:
                    file.Segments.Add((point(l, 0), point(l, 2)));
                    break;
                case "RECTANGLE" when !inGroup && l.Args.Count >= 4:
                {
                    var a = point(l, 0);
                    int w = mil(Number(l, 2)), h = mil(Number(l, 3));
                    var b = a with { Y = a.Y + h };
                    var c = new BoardPoint(a.X + w, a.Y + h);
                    var d = a with { X = a.X + w };
                    file.Segments.AddRange([(a, b), (b, c), (c, d), (d, a)]);
                    break;
                }
                case "ARC" when !inGroup && l.Args.Count >= 6:
                    AddArc(file, point(l, 0), point(l, 2), point(l, 4));
                    break;
            }
        }
    }

    private static void AddArc(BoardFile file, BoardPoint from, BoardPoint to, BoardPoint centre)
    {
        var points = ArcPoints(from, to, centre);
        for (var i = 0; i + 1 < points.Count; i++) file.Segments.Add((points[i], points[i + 1]));
    }

    /// <summary>Counterclockwise from one end to the other.</summary>
    private static List<BoardPoint> ArcPoints(BoardPoint from, BoardPoint to, BoardPoint centre)
    {
        var radius = Math.Sqrt(Math.Pow(from.X - centre.X, 2) + Math.Pow(from.Y - centre.Y, 2));
        var start = Math.Atan2(from.Y - centre.Y, from.X - centre.X);
        var end = Math.Atan2(to.Y - centre.Y, to.X - centre.X);
        if (end < start) end += 2 * Math.PI;
        List<BoardPoint> points = [from];
        for (var a = start + 0.1; a < end; a += 0.1)
            points.Add(new((int)(centre.X + radius * Math.Cos(a)), (int)(centre.Y + radius * Math.Sin(a))));
        points.Add(to);
        return points;
    }

    private static Dictionary<string, PadStack> PadStacks(List<Line> lines)
    {
        var found = new Dictionary<string, (bool Drilled, bool Top, bool Bottom)>();
        string? current = null;
        foreach (var l in lines)
        {
            if (l.Keyword == "PADSTACK" && l.Args.Count >= 1)
            {
                current = l.Args[0];
                found[current] = (l.Args.Count > 1 && Number(l, 1) != 0, false, false);
            }
            else if (l.Keyword == "PAD" && current is not null && l.Args.Count >= 2)
            {
                var s = found[current];
                found[current] = (s.Drilled, s.Top || l.Args[1] == "TOP", s.Bottom || l.Args[1] == "BOTTOM");
            }
        }
        return found.ToDictionary(f => f.Key, f => new PadStack(f.Value.Drilled,
            f.Value.Top == f.Value.Bottom ? Side.Both : f.Value.Top ? Side.Top : Side.Bottom));
    }

    private static Dictionary<string, List<ShapePin>> Shapes(List<Line> lines)
    {
        var shapes = new Dictionary<string, List<ShapePin>>(StringComparer.Ordinal);
        List<ShapePin>? current = null;
        foreach (var l in lines)
        {
            if (l.Keyword == "SHAPE" && l.Args.Count >= 1)
            {
                current = [];
                shapes.TryAdd(l.Args[0], current); // the first definition counts
            }
            else if (l.Keyword == "PIN" && current is not null && l.Args.Count >= 4)
            {
                // Is the second argument written in quotes?
                var afterName = l.Rest.StartsWith('"') ? l.Rest.IndexOf('"', 1) + 1 : l.Rest.IndexOfAny([' ', '\t']);
                var quoted = afterName > 0 && l.Rest[afterName..].TrimStart().StartsWith('"');
                current.Add(new ShapePin(l.Args[0], l.Args[1], quoted, Number(l, 2), Number(l, 3)));
            }
        }
        return shapes;
    }

    /// <summary>Conversion from the file's units to mil.</summary>
    private static Func<double, double> Units(List<Line> header)
    {
        var units = header.FirstOrDefault(l => l.Keyword == "UNITS");
        var per = units is { Args.Count: > 1 } ? Math.Truncate(Number(units, 1)) : 0;
        return units?.Args.FirstOrDefault() switch
        {
            "INCH" => v => v * 1000,
            "MM" => v => v * (100 / 2.54),
            "MM100" => v => v * (1 / 2.54),
            "USER" => v => per * v / 1000,
            "USERM" => v => per * v * (10 / 2.54),
            "USERMM" => v => per * v * (1 / 2.54),
            _ => v => v, // THOU, or not given
        };
    }

    private static double Number(Line line, int at) =>
        at < line.Args.Count && double.TryParse(line.Args[at], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    private static string Unquote(string text) =>
        text.Length > 1 && text[0] == '"' && text.IndexOf('"', 1) is var end and > 0 ? text[1..end] : text;

    private static Dictionary<string, List<Line>> Sections(byte[] data)
    {
        var utf8 = new UTF8Encoding(false, true);
        string text;
        try { text = utf8.GetString(data); }
        catch (DecoderFallbackException) { text = Encoding.Latin1.GetString(data); }

        var sections = new Dictionary<string, List<Line>>();
        List<Line>? current = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line[0] == '$')
            {
                if (line.StartsWith("$END", StringComparison.Ordinal)) current = null;
                else sections[line[1..]] = current = [];
                continue;
            }
            if (current is null) continue;
            var space = line.IndexOfAny([' ', '\t']);
            var keyword = space < 0 ? line : line[..space];
            var rest = space < 0 ? "" : line[space..].TrimStart();
            current.Add(new Line(keyword, Words(rest), rest));
        }
        return sections;
    }

    private static List<string> Words(string text)
    {
        var words = new List<string>();
        var i = 0;
        while (i < text.Length)
        {
            if (char.IsWhiteSpace(text[i])) { i++; continue; }
            if (text[i] == '"')
            {
                var close = text.IndexOf('"', i + 1);
                if (close < 0) close = text.Length;
                words.Add(text[(i + 1)..close]);
                i = close + 1;
                continue;
            }
            var start = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i])) i++;
            words.Add(text[start..i]);
        }
        return words;
    }
}
